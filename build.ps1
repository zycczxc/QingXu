$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $libraries = @('System', 'System.Core', 'System.Drawing', 'System.Windows.Forms',
        'System.Runtime.Serialization', 'System.Xml', 'System.Xaml', 'WPF\WindowsBase',
        'WPF\PresentationCore', 'WPF\PresentationFramework')
    $references = $libraries | ForEach-Object { '/reference:' + (Join-Path $framework "$_.dll") }
    $target = 'QingXu.exe'
    $assembly = [IO.Path]::GetFileNameWithoutExtension($target)
    $resources = @(Get-ChildItem assets -File | Where-Object Extension -ne '.ttf' | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" })
    # WPF resolves pack font URIs through the assembly's .g.resources stream.
    $fontResource = [IO.Path]::GetTempFileName()
    $writer = [Resources.ResourceWriter]::new($fontResource)
    try {
        $writer.AddResource('note.ttf', [IO.File]::OpenRead((Resolve-Path 'assets/note.ttf').Path), $true)
        foreach ($font in Get-ChildItem assets/fonts -File | Where-Object Extension -in '.ttf','.otf') {
            $license = [IO.Path]::ChangeExtension($font.FullName, '.txt')
            if (!(Test-Path -LiteralPath $license)) { throw "Missing font license: $license" }
            $resources += "/resource:$license,fonts.$($font.BaseName).txt"
            $writer.AddResource("fonts/$($font.Name)", [IO.File]::OpenRead($font.FullName), $true)
        }
    } finally {
        $writer.Dispose()
    }
    $resources += "/resource:$fontResource,$assembly.g.resources"
    $sources = Get-ChildItem src -Filter '*.cs' | ForEach-Object { $_.FullName }
    & "$framework\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ "/out:$target" /win32icon:assets\app.ico /win32manifest:src\app.manifest @references @resources @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Get-Item $target | Select-Object FullName,Length
} finally {
    if ($fontResource) { Remove-Item -LiteralPath $fontResource -ErrorAction SilentlyContinue }
    Pop-Location
}
