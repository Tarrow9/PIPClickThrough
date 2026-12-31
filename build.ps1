param([switch] $Test)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $common = @(
        '/nologo', '/codepage:65001', '/optimize+', '/warnaserror+'
        '/resource:assets\On.ico,On.ico', '/resource:assets\Off.ico,Off.ico'
        'PipWindows.cs', 'Hotkey.cs', 'HotkeyStore.cs', 'HotkeyDialog.cs', 'TrayMenu.cs', 'Tray.cs'
    )
    # Compiling directly over the installed EXE discards its hotkey stream.
    # Windows ReplaceFile preserves named streams when swapping in the new build.
    $exe = Join-Path $PSScriptRoot 'PiPClickThrough.exe'
    $stage = New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ([IO.Path]::GetRandomFileName()))
    $built = Join-Path $stage.FullName 'PiPClickThrough.exe'
    $tests = Join-Path $stage.FullName 'Tests.exe'
    try {
        & $compiler /target:winexe "/out:$built" /win32icon:assets\On.ico @common
        if ($LASTEXITCODE) { throw 'Build failed.' }
        if ($Test) {
            & $compiler /target:exe /main:Tests "/out:$tests" tests\Tests.cs @common
            if ($LASTEXITCODE) { throw 'Test build failed.' }
            & $tests
            if ($LASTEXITCODE) { throw 'Test failed.' }
        }
        if ([IO.File]::Exists($exe)) {
            [IO.File]::Replace($built, $exe, [NullString]::Value)
        } else {
            [IO.File]::Move($built, $exe)
        }
    }
    finally {
        [IO.File]::Delete($tests)
        [IO.File]::Delete($built)
        [IO.Directory]::Delete($stage.FullName)
    }
}
finally {
    Pop-Location
}
