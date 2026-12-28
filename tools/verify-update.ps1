param([Parameter(Mandatory=$true)][string]$Folder,[switch]$TestFeed)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$public=if($TestFeed){"$root\build\qa-public.cs"}else{"$root\native\ReleaseKey.cs"}
$xml=[regex]::Match((Get-Content $public -Raw),'<RSAKeyValue>.*?</RSAKeyValue>').Value
$info=Get-Content (Join-Path $Folder 'shiyi-update.json') -Raw -Encoding UTF8|ConvertFrom-Json
$body=[Convert]::FromBase64String($info.body)
$rsa=[Security.Cryptography.RSA]::Create()
try{
    $rsa.FromXmlString($xml)
    if(!$rsa.VerifyData($body,[Convert]::FromBase64String($info.signature),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Invalid release signature'}
}finally{$rsa.Dispose()}
$doc=[Text.Encoding]::UTF8.GetString($body)|ConvertFrom-Json
if($doc.platform -ne 'windows-x64' -or $doc.version -notmatch '^\d+\.\d+\.\d+$'){throw 'Wrong platform or version'}
foreach($type in 'installed','portable'){
    $file=$doc.$type
    $ext=if($type -eq 'installed'){'exe'}else{'zip'}
    if($file.name -cne "shiyi-windows-$($doc.version)-x64.$ext"){throw 'Incorrect package name'}
    $item=Get-Item -LiteralPath (Join-Path $Folder $file.name)
    if($item.Length -ne $file.size -or (Get-FileHash -LiteralPath $item.FullName).Hash -ne $file.sha256){throw 'Package size or digest mismatch'}
    if($ext -eq 'exe' -and $item.VersionInfo.FileVersion -ne "$($doc.version).0"){throw 'Installer version mismatch'}
    Write-Host "PASS signed $type $($file.name) $($file.size) bytes"
}
