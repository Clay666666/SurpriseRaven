[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDll,
    [Parameter(Mandatory)][string]$ModDll,
    [Parameter(Mandatory)][ValidateSet('0.111.1','0.114.0','0.115.0')][string]$GameVersion,
    [Parameter(Mandatory)][string]$RitsuRuntime,
    [Parameter(Mandatory)][string]$ReportPath,
    [string]$CecilPath
)
$ErrorActionPreference = 'Stop'
if (!$CecilPath) { $CecilPath = Join-Path $PSScriptRoot '../ilspy/Mono.Cecil.dll' }
Add-Type -Path (Resolve-Path -LiteralPath $CecilPath)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $GameDll).Path)
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $ModDll).Path)
$ritsu = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $RitsuRuntime).Path)
$godotPath = Join-Path (Split-Path (Resolve-Path -LiteralPath $GameDll).Path) 'GodotSharp.dll'
$godot = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($godotPath)
$assemblies = @($game, $mod, $ritsu, $godot)
$index = [System.Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$details = [System.Collections.Generic.List[object]]::new()
function Record($section, $name, [bool]$passed, $evidence) {
    $details.Add([ordered]@{ section=$section; target=$name; passed=$passed; evidence=$evidence })
}
function Parents($type) {
    while ($null -ne $type) {
        $type
        if ($null -eq $type.BaseType -or !$index.ContainsKey($type.BaseType.FullName)) { break }
        $type = $index[$type.BaseType.FullName]
    }
}
function Lookup($name) {
    if ($index.ContainsKey($name)) { return $index[$name] }
    $found = @($game.MainModule.Types | Where-Object Name -CEQ $name)
    if ($found.Count -ne 1) { throw "Expected a unique game type named $name. Found $($found.Count)." }
    $found[0]
}
function Attr($member, $name) {
    $member.CustomAttributes | Where-Object { $_.AttributeType.FullName -ceq "HarmonyLib.$name" }
}
function MethodArgs($method) {
    ($method.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join ','
}
function Target($type, $method, $parameters = $null) {
    [pscustomobject]@{ Type=$type; Method=$method; Arguments=$parameters }
}
$ancients = @('Pael','Tezcatara','Vakuu','Orobas','Nonupeipe','Tanx','Darv')
$events = 'MegaCrit.Sts2.Core.Events.EventOption'
function DynamicTargets($owner) {
    switch -CaseSensitive ($owner.Name) {
        'InventoryUpdates' { foreach ($name in 'Add','Remove') { Target NRelicInventory $name } }
        'RavenNativeLayoutHooks' {
            foreach ($name in '_Ready','AnimateIn') { Target NCommonBanner $name }
            foreach ($name in 'OnEnable','OnDisable','MoveToHidePosition') { Target NBackButton $name }
        }
        'MountedWidgetLayout' { foreach ($name in 'NCommonBanner','NBackButton') { Target $name OnWindowChange } }
        'InitialOptionsPatch' { foreach ($name in $ancients) { Target $name GenerateInitialOptions } }
        'InitialShopOffers' {
            Target MerchantInventory CreateForNormalMerchant
            $hasBlitz = @( (Lookup MerchantInventory).Methods | Where-Object Name -CEQ 'CreateForBlitzMerchant' ).Count -gt 0
            if ($hasBlitz) { Target MerchantInventory CreateForBlitzMerchant }
            Record 'merchant' 'MerchantInventory.CreateForBlitzMerchant (optional)' $true @{ present=$hasBlitz }
        }
        'GrabBagOffers' {
            $argsFilter = 'MegaCrit.Sts2.Core.Entities.Relics.RelicRarity,System.Func`2<MegaCrit.Sts2.Core.Models.RelicModel,System.Boolean>,MegaCrit.Sts2.Core.Runs.IRunState'
            foreach ($name in 'PullFromFront','PullFromBack') { Target RelicGrabBag $name $argsFilter }
        }
        'ShopPurchase' {
            $new = @( (Lookup MerchantRelicEntry).Methods | Where-Object Name -CEQ 'OnTryPurchaseInternal' )
            if ($new.Count) { Target MerchantRelicEntry OnTryPurchaseInternal } else { Target MerchantRelicEntry OnTryPurchase }
        }
        default { throw "Unmapped dynamic Harmony target selector $($owner.FullName)" }
    }
}
function StaticTarget($attr) {
    $values = $attr.ConstructorArguments
    if ($values.Count -lt 2 -or $values[0].Type.FullName -cne 'System.Type' -or $values[1].Type.FullName -cne 'System.String') {
        throw "Unsupported HarmonyPatch constructor $($attr.Constructor.FullName)"
    }
    $constraint = $null
    if ($values.Count -gt 2) {
        if ($values.Count -ne 3 -or $values[2].Type.FullName -cne 'System.Type[]') { throw "Unsupported Harmony target argument list" }
        $constraint = ($values[2].Value | ForEach-Object { $_.Value.FullName }) -join ','
    }
    Target $values[0].Value.FullName $values[1].Value $constraint
}
function AuditPatch($patch, $target) {
    $type = Lookup $target.Type
    $candidates = @($type.Methods | Where-Object {
        $_.Name -ceq $target.Method -and ($null -eq $target.Arguments -or (MethodArgs $_) -ceq $target.Arguments)
    })
    $label = "$($patch.DeclaringType.Name).$($patch.Name) -> $($type.Name).$($target.Method)"
    if ($candidates.Count -ne 1) { Record 'harmony' $label $false @{ candidates=@($candidates | ForEach-Object FullName) }; return }
    $original = $candidates[0]
    $valid = $true
    $bindings = foreach ($param in $patch.Parameters) {
        $name = $param.Name
        $expect = $param.ParameterType.FullName.TrimEnd('&')
        $actual = $null
        $ok = $false
        if ($name.StartsWith('___')) {
            $fieldName = $name.Substring(3)
            $field = @(foreach ($base in (Parents $type)) { $base.Fields | Where-Object Name -CEQ $fieldName }) | Select-Object -First 1
            $actual = $field.FieldType.FullName
            $ok = $expect -ceq $actual
        } elseif ($name -ceq '__instance') {
            $actual = $type.FullName
            $ok = !$original.IsStatic -and ((Parents $type | ForEach-Object FullName) -ccontains $expect)
        } elseif ($name -ceq '__result') {
            $actual = $original.ReturnType.FullName
            $ok = $expect -ceq $actual
        } elseif ($name -in '__state','__exception','__originalMethod' -or ($patch.Name -ceq 'Transpiler' -and $name -ceq 'instructions')) {
            $actual = 'Harmony-supplied'
            $ok = $true
        } else {
            $argument = @($original.Parameters | Where-Object Name -CEQ $name) | Select-Object -First 1
            if ($argument) { $actual = $argument.ParameterType.FullName.TrimEnd('&') }
            $ok = $expect -ceq $actual
        }
        if (!$ok) { $valid = $false }
        [ordered]@{ parameter=$name; patch_type=$param.ParameterType.FullName; host_type=$actual; passed=$ok }
    }
    Record 'harmony' $label $valid @{ method=$original.FullName; static=$original.IsStatic; host_arguments=@($original.Parameters | ForEach-Object Name); bindings=@($bindings | Where-Object { $_ }) }
    if ($patch.Name -ceq 'Transpiler') {
        $sites = @($original.Body.Instructions | Where-Object {
            ($_.OpCode.Name -ceq 'ldstr' -and $_.Operand -ceq 'global_position') -or
            ($_.OpCode.Name -in 'call','callvirt' -and $_.Operand.DeclaringType.FullName -ceq 'Godot.Control' -and
                $_.Operand.Name -in 'get_GlobalPosition','set_GlobalPosition')
        } | ForEach-Object { $_.ToString() })
        Record 'coordinate_il' "$($type.Name).$($original.Name)" ($sites.Count -eq 1 -and !$original.IsStatic -and $original.Parameters.Count -eq 0) $sites
    }
}
function CheckMember($typeName, $kind, $name, $expected) {
    $type = Lookup $typeName
    $member = @(foreach ($item in (Parents $type)) {
        if ($kind -ceq 'field') { $item.Fields | Where-Object Name -CEQ $name }
        else { $item.Properties | Where-Object Name -CEQ $name }
    }) | Select-Object -First 1
    $actual = if ($kind -ceq 'field') { $member.FieldType.FullName } else { $member.PropertyType.FullName }
    $accessor = if ($kind -ceq 'setter') { $member.SetMethod } elseif ($kind -ceq 'getter') { $member.GetMethod } else { $member }
    Record 'reflection' "$typeName.$name ($kind)" ([bool]$accessor -and ($expected -ccontains $actual)) @{ actual=$member.FullName; expected=@($expected); accessor=$accessor.FullName }
}
try {
    if ($mod.Name.Name -cne 'SurpriseRaven' -or $game.Name.Name -cne 'sts2' -or
        $ritsu.Name.Name -cne 'STS2-RitsuLib.Runtime' -or $godot.Name.Name -cne 'GodotSharp') {
        throw 'Expected the SurpriseRaven Mod, sts2, its adjacent GodotSharp assembly and the selected RitsuLib runtime.'
    }
    foreach ($asm in $assemblies) { foreach ($type in $asm.MainModule.GetTypes()) { if (!$index.ContainsKey($type.FullName)) { $index.Add($type.FullName,$type) } } }
    foreach ($owner in $mod.MainModule.GetTypes()) {
        $classAttr = Attr $owner HarmonyPatch
        $selector = @($owner.Methods | Where-Object Name -in 'TargetMethod','TargetMethods')
        $dynamic = if ($classAttr -and $selector.Count) { @(DynamicTargets $owner) }
        foreach ($patch in $owner.Methods) {
            $attr = Attr $patch HarmonyPatch
            $kinds = @($patch.CustomAttributes | Where-Object { $_.AttributeType.FullName -in 'HarmonyLib.HarmonyPrefix','HarmonyLib.HarmonyPostfix','HarmonyLib.HarmonyTranspiler','HarmonyLib.HarmonyFinalizer' })
            if (!$attr -and !$kinds.Count -and !($classAttr -and $patch.Name -in 'Prefix','Postfix','Finalizer','Transpiler')) { continue }
            if ($attr) { $targets = @(StaticTarget $attr) }
            elseif ($classAttr.ConstructorArguments.Count) { $targets = @(StaticTarget $classAttr) }
            elseif ($selector.Count) { $targets = @($dynamic) }
            else { throw "Cannot locate Harmony target for $($patch.FullName)" }
            foreach ($target in $targets) { AuditPatch $patch $target }
        }
    }
    $collectionTypes = @('System.Collections.Generic.List`1<','System.Collections.Generic.IEnumerable`1<','System.Collections.Generic.IReadOnlyList`1<') | ForEach-Object { $_+$events+'>' }
    $poolProperties = @{
        Pael='OptionPool1 OptionPool2 OptionPool3'; Tezcatara='OptionPool1 OptionPool2 OptionPool3'; Vakuu='Pool1 Pool2 Pool3';
        Orobas='OptionPool1 OptionPool2 OptionPool3 SeaGlassOptions'; Nonupeipe='OptionPool'; Tanx='BaseOptionPool'; Darv='AllPossibleOptions'
    }
    $singleOptions = @{
        Pael='PaelsClawOption PaelsToothOption PaelsGrowthOption PaelsLegionOption'; Tezcatara='NutritiousSoupOption';
        Nonupeipe='BeautifulBraceletEventOption'; Tanx='TriBoomerangOption'; Orobas='PrismaticGemOption'
    }
    foreach ($type in $ancients) {
        foreach ($name in $poolProperties[$type].Split(' ')) { CheckMember $type getter $name $collectionTypes }
        if ($singleOptions.ContainsKey($type)) { foreach ($name in $singleOptions[$type].Split(' ')) { CheckMember $type getter $name $events } }
    }
    CheckMember ActModel field _rooms 'MegaCrit.Sts2.Core.Rooms.RoomSet'
    CheckMember LinkedRewardSet field _rewards 'System.Collections.Generic.List`1<MegaCrit.Sts2.Core.Rewards.Reward>'
    CheckMember NOverlayStack field _overlays 'System.Collections.Generic.List`1<MegaCrit.Sts2.Core.Nodes.Screens.Overlays.IOverlayScreen>'
    CheckMember NClickableControl field _isPressed 'System.Boolean'
    CheckMember NClickableControl field _ignoreDragThreshold 'System.Single'
    CheckMember NTreasureRoom field _isRelicCollectionOpen 'System.Boolean'
    $crystal = Lookup NCrystalSphereScreen
    $nativeProceed = if ($GameVersion -eq '0.111.1') { 'ProceedFromTerminalRewardsScreen' } else { 'Proceed' }
    $crystalButton = $crystal.Methods | Where-Object Name -CEQ 'OnProceedButtonPressed'
    $proceedCalls = @($crystalButton.Body.Instructions | Where-Object {
        $_.OpCode.Name -in 'call','callvirt' -and $_.Operand.DeclaringType.FullName -ceq 'MegaCrit.Sts2.Core.Runs.RunManager' -and
        $_.Operand.Name -ceq $nativeProceed
    } | ForEach-Object ToString)
    Record 'navigation' 'Crystal sphere Proceed uses the native version-specific run route' ($proceedCalls.Count -eq 1) $proceedCalls
    $rewardButton = (Lookup NRewardsScreen).Methods | Where-Object Name -CEQ 'TryEnableProceedButton'
    $proceedGate = @($rewardButton.Body.Instructions | Where-Object {
        $_.OpCode.Name -ceq 'call' -and $_.Operand.DeclaringType.FullName -ceq 'MegaCrit.Sts2.Core.Hooks.Hook' -and
        $_.Operand.Name -ceq 'ShouldProceedToNextMapPoint'
    } | ForEach-Object ToString)
    Record 'navigation' 'Rewards button checks map permission synchronously' ($proceedGate.Count -eq 1) $proceedGate
    if ($GameVersion -in '0.114.0','0.115.0') {
        CheckMember 'MegaCrit.Sts2.Core.Models.Relics.Byrdine' getter Hair 'System.String'
    }
    $resultType = Lookup RelicPickingResult
    $playersArg = 'System.Collections.Generic.List`1<MegaCrit.Sts2.Core.Entities.Players.Player>'
    $moveArg = 'System.Func`1<MegaCrit.Sts2.Core.Entities.TreasureRelicPicking.RelicPickingFightMove>'
    $fightArgs = if ([version]$GameVersion -ge [version]'0.113.0') {
        "$playersArg,MegaCrit.Sts2.Core.Models.RelicModel,System.Int32,$moveArg"
    } else {
        "$playersArg,MegaCrit.Sts2.Core.Models.RelicModel,$moveArg"
    }
    $fight = @($resultType.Methods | Where-Object {
        $_.Name -ceq 'GenerateRelicFight' -and $_.IsPublic -and $_.IsStatic -and
        $_.ReturnType.FullName -ceq $resultType.FullName -and (MethodArgs $_) -ceq $fightArgs
    })
    Record 'reflection' 'RelicPickingResult.GenerateRelicFight' ($fight.Count -eq 1) @{ arguments=$fightArgs; method=@($fight | ForEach-Object FullName) }
    $mapSync = Lookup MapSelectionSynchronizer
    $move = @($mapSync.Methods | Where-Object {
        $_.Name -ceq 'MoveToMapCoord' -and !$_.IsStatic -and $_.Parameters.Count -eq 0 -and $_.ReturnType.FullName -ceq 'System.Void'
    })
    $mapEntry = @($mapSync.Methods | Where-Object Name -CEQ 'PlayerVotedForMapCoord')
    $moveCalls = @($mapEntry.Body.Instructions | Where-Object {
        $_.OpCode.Name -in 'call','callvirt' -and $_.Operand.FullName -ceq $move.FullName
    })
    Record 'multiplayer' 'Completed map vote reaches the gated MoveToMapCoord()' ($move.Count -eq 1 -and $moveCalls.Count -eq 1) @{ entry=$mapEntry.FullName; move=$move.FullName }
    CheckMember EventModel setter Owner 'MegaCrit.Sts2.Core.Entities.Players.Player'
    CheckMember MerchantRelicEntry setter Model 'MegaCrit.Sts2.Core.Models.RelicModel'
    CheckMember RunState setter NextRoomId 'System.Int32'
    CheckMember AbstractRoom setter Id 'System.Nullable`1<System.Int32>'
    CheckMember 'Godot.Control' getter GlobalPosition 'Godot.Vector2'
    CheckMember 'Godot.Control' setter GlobalPosition 'Godot.Vector2'
    $inventoryType = 'System.Collections.Generic.List`1<MegaCrit.Sts2.Core.Entities.Merchant.MerchantInventory>'
    if ((Lookup MerchantRoom).Properties | Where-Object Name -CEQ 'Inventories') { CheckMember MerchantRoom getter Inventories $inventoryType }
    else {
        $sync = (Lookup RunManager).Properties | Where-Object Name -CEQ 'MerchantSynchronizer'
        Record 'merchant' 'RunManager.MerchantSynchronizer getter' ($null -ne $sync.GetMethod -and $sync.GetMethod.IsPublic) $sync.FullName
        if ($sync) { CheckMember $sync.PropertyType.FullName field _inventories $inventoryType }
    }
    $after = @((Lookup RelicModel).Methods | Where-Object { $_.Name -ceq 'AfterObtained' -and $_.Parameters.Count -eq 0 -and $_.IsPublic -and !$_.IsStatic })
    Record 'reflection' 'RelicModel.AfterObtained()' ($after.Count -eq 1 -and $after[0].ReturnType.FullName -ceq 'System.Threading.Tasks.Task') @($after | ForEach-Object FullName)
    $runtimeRefs = @($mod.MainModule.AssemblyReferences | Where-Object Name -CEQ 'STS2-RitsuLib.Runtime')
    Record 'ritsulib' 'Compile and Workshop runtime versions match' ($runtimeRefs.Count -eq 1 -and $runtimeRefs[0].Version -eq $ritsu.Name.Version) @{
        compiled = @($runtimeRefs | ForEach-Object FullName)
        workshop = $ritsu.Name.FullName
    }
    $registry = 'STS2RitsuLib.RunData.RunSavedDataRegistry'
    $serial = 'MegaCrit.Sts2.Core.Saves.SerializableRun'
    $ritsuContracts = @(
        @($registry, 'BuildPayload', 'MegaCrit.Sts2.Core.Runs.RunState', 'System.String'),
        @($registry, 'ImportPayloadIntoRun', 'MegaCrit.Sts2.Core.Runs.RunState,System.String', 'System.Void'),
        @($registry, 'InjectIntoUtf8Json', "System.Byte[],$serial", 'System.Byte[]'),
        @($registry, 'AttachDocumentFromJson', "$serial,System.String", 'System.Void'),
        @('STS2RitsuLib.Interop.ModTypeDiscoveryHub', 'RegisterModAssembly', 'System.String,System.Reflection.Assembly', 'System.Void'),
        @('STS2RitsuLib.RitsuLibFramework', 'GetRunSavedDataStore', 'System.String', 'STS2RitsuLib.RunData.RunSavedDataStore'),
        @('STS2RitsuLib.RitsuLibFramework', 'CreateLogger', 'System.String,MegaCrit.Sts2.Core.Logging.LogType', 'MegaCrit.Sts2.Core.Logging.Logger')
    )
    foreach ($contract in $ritsuContracts) {
        $t = $ritsu.MainModule.GetType($contract[0])
        $method = @($t.Methods | Where-Object { $_.Name -ceq $contract[1] -and (MethodArgs $_) -ceq $contract[2] -and $_.IsStatic -and $_.IsPublic -and $_.ReturnType.FullName -ceq $contract[3] })
        Record 'ritsulib' "$($contract[0]).$($contract[1])" ($method.Count -eq 1) @($method | ForEach-Object FullName)
    }
    $entry = $mod.MainModule.GetType('SurpriseRaven.ModEntry').Methods | Where-Object Name -CEQ 'Initialize'
    $calls = @($entry.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { "$($_.Operand.DeclaringType.FullName)::$($_.Operand.Name)" })
    $registration = [array]::IndexOf($calls,'STS2RitsuLib.Interop.ModTypeDiscoveryHub::RegisterModAssembly')
    $patchAll = [array]::IndexOf($calls,'HarmonyLib.Harmony::PatchAll')
    Record 'initialization' 'RegisterModAssembly before Harmony.PatchAll' ($registration -ge 0 -and $patchAll -gt $registration) $calls
    $coordinateChecks = @($details | Where-Object { $_.section -ceq 'coordinate_il' })
    if ($coordinateChecks.Count -ne 5 -or !($details | Where-Object { $_.section -ceq 'harmony' })) {
        throw 'Missing expected Harmony or native layout patch coverage.'
    }
} catch {
    Record 'audit_error' 'Metadata audit' $false $_.Exception.Message
} finally {
    foreach ($asm in $assemblies) { $asm.Dispose() }
}
$failures = @($details | Where-Object { !$_.passed })
$status = if ($failures.Count) { 'failed' } else { 'passed' }
$report = [ordered]@{
    game_version=$GameVersion; game_dll_sha256=(Get-FileHash $GameDll).Hash; mod_sha256=(Get-FileHash $ModDll).Hash
    ritsu_runtime_sha256=(Get-FileHash $RitsuRuntime).Hash; godot_sha256=(Get-FileHash $godotPath).Hash
    status=$status; details=$details
}
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $ReportPath -Encoding UTF8
if ($failures.Count) { throw "Raven static audit failed for $($failures.Count) checks. See $ReportPath" }
Write-Output "Raven static audit passed ($($details.Count) checks). $ReportPath"
