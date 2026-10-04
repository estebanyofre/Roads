function Resolve-UnityEditorPath {
    param(
        [Parameter(Mandatory = $true)]
        [string]$ProjectPath,
        [string]$EditorPath
    )

    if (-not [string]::IsNullOrWhiteSpace($EditorPath)) {
        $resolvedEditorPath = [IO.Path]::GetFullPath($EditorPath)
        if (-not (Test-Path -LiteralPath $resolvedEditorPath)) {
            throw "Unity no encontrado: $resolvedEditorPath. Usar -EditorPath con el ejecutable instalado."
        }
        return $resolvedEditorPath
    }

    $projectVersionFile = Join-Path $ProjectPath 'ProjectSettings\ProjectVersion.txt'
    if (-not (Test-Path -LiteralPath $projectVersionFile -PathType Leaf)) {
        throw "No se pudo determinar la versión de Unity para '$ProjectPath': falta ProjectSettings\ProjectVersion.txt (versión no especificada). Use -EditorPath con el ejecutable instalado."
    }

    $projectVersionContents = Get-Content -LiteralPath $projectVersionFile -Raw
    $versionMatch = [regex]::Match($projectVersionContents, '(?m)^\s*m_EditorVersion:\s*(?<version>\S+)\s*$')
    if (-not $versionMatch.Success) {
        throw "No se pudo determinar la versión de Unity desde '$projectVersionFile' (versión no especificada). Use -EditorPath con el ejecutable instalado."
    }

    $editorVersion = $versionMatch.Groups['version'].Value
    if ($editorVersion -notmatch '^\d+(?:\.\d+)+[abfp]\d+$') {
        throw "La versión fijada '$editorVersion' en '$projectVersionFile' no es válida. Use -EditorPath con el ejecutable instalado."
    }

    $editorRoot = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Unity\Hub\Editor'
    $resolvedEditorPath = Join-Path $editorRoot "$editorVersion\Editor\Unity.exe"
    if (-not (Test-Path -LiteralPath $resolvedEditorPath -PathType Leaf)) {
        throw "Unity $editorVersion no está instalado en '$resolvedEditorPath'. Use -EditorPath con el ejecutable instalado."
    }

    return $resolvedEditorPath
}
