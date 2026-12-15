param(
    [Parameter(Mandatory = $true)][string]$GameRoot,
    [Parameter(Mandatory = $true)][string]$Output
)
$ErrorActionPreference = 'Stop'
$taskGame = [IO.Path]::GetFullPath($GameRoot)
$taskOutput = [IO.Path]::GetFullPath($Output)
if ($taskOutput.StartsWith($taskGame.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or $taskOutput -eq $taskGame) {
    throw 'Audit output must be outside the game directory.'
}
$taskManaged = Join-Path $taskGame 'Graveyard Keeper_Data/Managed'
Add-Type -Path (Join-Path $taskGame 'BepInEx/core/Mono.Cecil.dll')
$taskResolver = New-Object Mono.Cecil.DefaultAssemblyResolver
$taskResolver.AddSearchDirectory($taskManaged)
$taskParameters = New-Object Mono.Cecil.ReaderParameters
$taskParameters.AssemblyResolver = $taskResolver
$taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $taskManaged 'Assembly-CSharp.dll'), $taskParameters)
$taskSchema = @{}
$taskPrimitive = @{
    'System.String'='string'; 'System.Boolean'='bool'; 'System.Byte'='u1'; 'System.SByte'='i1';
    'System.Int16'='i2'; 'System.UInt16'='u2'; 'System.Int32'='i4'; 'System.UInt32'='u4';
    'System.Int64'='i8'; 'System.UInt64'='u8'; 'System.Single'='f4'; 'System.Double'='f8'
}
function Add-AuditType($taskReference) {
    $taskName = $taskReference.FullName
    if ($taskSchema.ContainsKey($taskName)) { return }
    if ($taskPrimitive.ContainsKey($taskName)) { $taskSchema[$taskName] = @{ kind=$taskPrimitive[$taskName] }; return }
    if ($taskReference -is [Mono.Cecil.ArrayType]) {
        if ($taskReference.Rank -ne 1) { throw ('Unsupported array rank: ' + $taskName) }
        $taskSchema[$taskName] = @{kind='array'; element=$taskReference.ElementType.FullName}
        Add-AuditType $taskReference.ElementType
        return
    }
    if ($taskReference -is [Mono.Cecil.GenericInstanceType]) {
        if ($taskReference.ElementType.FullName -ne 'System.Collections.Generic.List`1') { throw ('Unsupported generic: ' + $taskName) }
        $taskElement = $taskReference.GenericArguments[0]
        $taskSchema[$taskName] = @{kind='array'; element=$taskElement.FullName}
        Add-AuditType $taskElement
        return
    }
    $taskDefinition = $taskReference.Resolve()
    if ($taskDefinition.IsEnum) {
        $taskUnderlying = ($taskDefinition.Fields | Where-Object Name -eq 'value__').FieldType
        $taskSchema[$taskName] = @{kind='enum'; element=$taskUnderlying.FullName}
        Add-AuditType $taskUnderlying
        return
    }
    $taskLineage = New-Object 'System.Collections.Generic.List[Mono.Cecil.TypeDefinition]'
    $taskCurrent = $taskDefinition
    while ($taskCurrent -and $taskCurrent.FullName -ne 'System.Object') {
        if ($taskCurrent.FullName -eq 'UnityEngine.Object') { throw ('Unity object pointer is not supported in definition schema: ' + $taskName) }
        $taskLineage.Insert(0, $taskCurrent)
        $taskCurrent = if ($taskCurrent.BaseType) { $taskCurrent.BaseType.Resolve() } else { $null }
    }
    $taskMembers = New-Object 'System.Collections.Generic.List[object]'
    $taskSchema[$taskName] = @{kind='class'; fields=$taskMembers}
    foreach ($taskBase in $taskLineage) {
        foreach ($taskField in $taskBase.Fields) {
            if ($taskField.IsStatic -or $taskField.IsLiteral -or $taskField.IsInitOnly -or $taskField.IsNotSerialized) { continue }
            $taskExplicit = @($taskField.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'UnityEngine.SerializeField' }).Count -gt 0
            if (!$taskField.IsPublic -and !$taskExplicit) { continue }
            $taskMembers.Add(@{name=$taskField.Name; type=$taskField.FieldType.FullName})
            Add-AuditType $taskField.FieldType
        }
    }
}
function Get-AuditMethod($taskTypeName, $taskMethodName) {
    $taskType = $taskAssembly.MainModule.GetTypes() | Where-Object FullName -eq $taskTypeName
    if (!$taskType) { throw ('Missing game type: ' + $taskTypeName) }
    return @($taskType.Methods | Where-Object { $_.Name -eq $taskMethodName } | ForEach-Object {
        @{signature=$_.FullName; il=@($_.Body.Instructions | ForEach-Object ToString)}
    })
}
try {
    foreach ($taskTypeName in @('ItemDefinition', 'VendorDefinition', 'CraftDefinition')) {
        Add-AuditType ($taskAssembly.MainModule.Types | Where-Object FullName -eq $taskTypeName)
    }
    $taskEvidence = @{}
    foreach ($taskRequest in @(
        @('Vendor','CanBuyItem'), @('Vendor','CanTradeItemType'), @('VendorDefinition','GetProductTypes'),
        @('Trading','GetTotalBalance'), @('Trading','GetSingleItemCostInPlayerInventory'),
        @('SmartExpression','EvaluateBoolean'), @('PlayersTavernEngine','.ctor'),
        @('TavernEventReportGUI','OpenPlayersTavernEventResult')
    )) {
        $taskEvidence[$taskRequest[0] + '.' + $taskRequest[1]] = Get-AuditMethod $taskRequest[0] $taskRequest[1]
    }
    $taskEventEnum = @{}
    $taskEventType = $taskAssembly.MainModule.GetTypes() | Where-Object FullName -eq 'TavernEventDefinition/TavernEventType'
    foreach ($taskField in $taskEventType.Fields | Where-Object HasConstant) { $taskEventEnum[$taskField.Name] = $taskField.Constant }
    $taskResult = @{schema=$taskSchema; methods=$taskEvidence; tavernEventTypes=$taskEventEnum; assemblySha256=(Get-FileHash -LiteralPath (Join-Path $taskManaged 'Assembly-CSharp.dll')).Hash.ToLowerInvariant()}
    $taskParent = Split-Path -Parent $taskOutput
    New-Item -ItemType Directory -Path $taskParent -Force | Out-Null
    $taskResult | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $taskOutput -Encoding utf8
    Write-Output ('Wrote read-only definition schema and IL evidence: ' + $taskOutput)
} finally {
    $taskAssembly.Dispose()
    $taskResolver.Dispose()
}
