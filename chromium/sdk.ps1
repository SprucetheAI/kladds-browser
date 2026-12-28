# The Windows SDK Chromium asks for (SDK_VERSION in its build/vs_toolchain.py), from Microsoft, if the machine lacks it
$at = 'C:\Program Files (x86)\Windows Kits\10'; $v = '10.0.28000.0'
if ((Test-Path "$at\Include\$v\um") -and (Test-Path "$at\Debuggers\x64\dbghelp.dll")) { "SDK $v is here"; exit 0 }
$f = "$env:TEMP\winsdksetup.exe"
Invoke-WebRequest 'https://download.microsoft.com/download/38ab8f6d-3676-4860-ae84-3361308b9d7f/KIT_BUNDLE_WINDOWSSDK_MEDIACREATION/winsdksetup.exe' -OutFile $f
if ((Get-AuthenticodeSignature $f).SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'not signed by Microsoft' }
$p = Start-Process $f '/features OptionId.DesktopCPPx64 OptionId.DesktopCPPx86 OptionId.WindowsDesktopDebuggers OptionId.UWPCPP OptionId.SigningTools /q /norestart /ceip off' -PassThru -Wait
if ($p.ExitCode -ne 0 -or -not (Test-Path "$at\Include\$v\um")) { throw "the SDK did not install: $($p.ExitCode)" }
"SDK $v installed"
