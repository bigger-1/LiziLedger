param([switch]$Test)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$hash='CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
New-Item -ItemType Directory -Path .build,dist -Force | Out-Null
if(!(Test-Path .build\sdk.zip)){throw 'Download WebView2 1.0.4402.50 to .build\sdk.zip per README first.'}
if((Get-FileHash .build\sdk.zip -Algorithm SHA256).Hash -ne $hash){throw 'SDK SHA256 mismatch'}
Expand-Archive -LiteralPath .build\sdk.zip -DestinationPath .build\sdk -Force
$core='.build\sdk\lib\net462\Microsoft.Web.WebView2.Core.dll'
$forms='.build\sdk\lib\net462\Microsoft.Web.WebView2.WinForms.dll'
$loader='.build\sdk\runtimes\win-x64\native\WebView2Loader.dll'
$flags=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/r:System.Web.Extensions.dll',"/r:$core","/r:$forms","/res:$core,Microsoft.Web.WebView2.Core","/res:$forms,Microsoft.Web.WebView2.WinForms","/res:$loader,loader",'/res:app.html,app','/res:.build\sdk\LICENSE.txt,license','/res:.build\sdk\NOTICE.txt,notice','/win32icon:app.ico')
if($Test){$flags+=@('/define:TEST','/out:.build\Test.exe','/res:test.txt,test')}else{$flags+='/out:dist\LiziLedger.exe'}
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @flags Main.cs Desktop.cs Storage.cs
if($LASTEXITCODE -ne 0){throw 'Build failed'}
if($Test){
    $run=New-Item -ItemType Directory -Path (Join-Path .build ([guid]::NewGuid().ToString('N')))
    Copy-Item .build\Test.exe -Destination $run.FullName
    $data=New-Item -ItemType Directory -Path (Join-Path $run.FullName 'sandbox\data') -Force
    '{"version":1,"rows":[{"t":"\u65e9\u9910","n":10,"c":0,"d":"2024-02-29","id":"test","time":"09:00"}]}' | Set-Content -LiteralPath (Join-Path $data.FullName 'ledger.json') -Encoding UTF8
    $p=Start-Process -FilePath (Join-Path $run.FullName Test.exe) -WindowStyle Hidden -PassThru
    if(!$p.WaitForExit(60000)){throw "test timeout $($p.Id)"}
    Write-Output $run.FullName
    $fail=Join-Path $run.FullName failure.txt
    if(Test-Path $fail){throw (Get-Content $fail -Raw -Encoding utf8)}
    if($p.ExitCode -ne 0 -or (Get-Content (Join-Path $run.FullName 'sandbox\tests.txt') -Tail 1) -ne 'PASS'){throw 'Tests failed'}
    Write-Output 'PASS'
}
