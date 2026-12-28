# The release key stays outside the source tree and is bound to this Windows user.
function Open-ShiyiSigningKey {
    param([switch]$Initialize,[switch]$TestKey)
    $folder=Join-Path $env:LOCALAPPDATA 'Shiyi\Publisher'
    $name=if($TestKey){'qa'}else{'windows-v1'}
    $file=Join-Path $folder "$name.dpapi"
    $public=if($TestKey){'build\qa-public.cs'}else{'native\ReleaseKey.cs'}
    $rsa=[Security.Cryptography.RSA]::Create(3072)
    $scope=[Security.Cryptography.DataProtectionScope]::CurrentUser
    if (Test-Path -LiteralPath $file) {
        $secret=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($file),$null,$scope)
        $rsa.FromXmlString([Text.Encoding]::UTF8.GetString($secret))
        [array]::Clear($secret)
    } elseif ($Initialize -and !(Test-Path -LiteralPath $public)) {
        [void][IO.Directory]::CreateDirectory($folder)
        $secret=[Text.Encoding]::UTF8.GetBytes($rsa.ToXmlString($true))
        $blob=[Security.Cryptography.ProtectedData]::Protect($secret,$null,$scope)
        [array]::Clear($secret)
        $stream=[IO.File]::Open($file,[IO.FileMode]::CreateNew)
        try{$stream.Write($blob,0,$blob.Length)}finally{$stream.Dispose()}
    } else {throw 'The signing key for this release is unavailable. Do not replace the embedded public key.'}
    $xml=$rsa.ToXmlString($false)
    $code='namespace Shiyi { internal static class ReleaseKey { internal const string Xml = "'+$xml+'"; } }'
    if ((Test-Path -LiteralPath $public) -and (Get-Content -LiteralPath $public -Raw).Trim() -cne $code){throw 'Signing identity mismatch'}
    if ($Initialize) {[IO.File]::WriteAllText([IO.Path]::GetFullPath($public),$code+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))}
    if (!(Test-Path -LiteralPath $public)){throw 'No embedded key'}
    return $rsa
}
function Write-ShiyiManifest {
    param($Version,$Folder,$Notes,[switch]$TestKey)
    $rsa=Open-ShiyiSigningKey -TestKey:$TestKey
    try{
        $manifest=[ordered]@{version=$Version;platform='windows-x64';notes=$Notes}
        foreach($entry in @(@('portable','zip'),@('installed','exe'))){
            $name="shiyi-windows-$Version-x64."+$entry[1]
            $path=Join-Path $Folder $name
            $manifest[$entry[0]]=[ordered]@{name=$name;size=(Get-Item -LiteralPath $path).Length;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
        }
        $bytes=[Text.Encoding]::UTF8.GetBytes(($manifest|ConvertTo-Json -Depth 6 -Compress))
        $sig=$rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $envelope=[ordered]@{body=[Convert]::ToBase64String($bytes);signature=[Convert]::ToBase64String($sig)}
        $envelope|ConvertTo-Json -Compress|Set-Content -LiteralPath (Join-Path $Folder 'shiyi-update.json') -Encoding utf8NoBOM
    }finally{$rsa.Dispose()}
}
