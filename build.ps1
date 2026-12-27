# Offline debug build (Windows PowerShell 5.1+). Unity supplies Android SDK,
# OpenJDK and the ARCore AAR. Neither the editor nor Gradle has to be running.
param(
    [string]$UnityData = 'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data',
    [string]$AndroidPlayer = "$UnityData\PlaybackEngines\AndroidPlayer",
    [string]$ArcorePackage = "$UnityData\Resources\PackageManager\Editor\com.unity.xr.arcore-6.6.2.tgz"
)

$ErrorActionPreference = 'Stop'
function Invoke-DeskTool([string]$Tool) {
    & $Tool @args
    if ($LASTEXITCODE -ne 0) { throw "$Tool failed with exit code $LASTEXITCODE" }
}

$jdk = "$AndroidPlayer\OpenJDK\bin"
$tools = "$AndroidPlayer\SDK\build-tools\36.0.0"
$platform = "$AndroidPlayer\SDK\platforms\android-36\android.jar"
$aapt2 = "$tools\aapt2.exe"
$signer = "$tools\lib\apksigner.jar"
$android = "$PSScriptRoot\android"
$assets = "$PSScriptRoot\web"
$out = "$PSScriptRoot\build"
$apk = "$out\DeskPlanner.apk"
$key = "$out\deskplanner-debug.keystore"

foreach ($file in @("$jdk\javac.exe", $platform, $aapt2, $signer, $ArcorePackage)) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing dependency: $file" }
}
foreach ($asset in @('index.html','layout.js','app.js','renderer.js','models.js','style.css')) {
    if (!(Test-Path -LiteralPath "$assets\$asset" -PathType Leaf)) { throw "Missing web/$asset" }
}

# Each run gets an empty workspace, so deleted sources cannot enter later builds.
$null = New-Item -ItemType Directory -Force -Path $out
$scratch = Join-Path $out ([Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $scratch
try {
    $core = "$scratch\arcore"
    $gen = "$scratch\generated"
    $classes = "$scratch\classes"
    $payload = "$scratch\payload"
    $null = New-Item -ItemType Directory -Path $core, $gen, $classes, $payload

    Write-Host '[1/5] Extracting Google ARCore from the local Unity package'
    Invoke-DeskTool tar.exe -xzf $ArcorePackage -C $scratch 'package/Runtime/Android/arcore_client.aar'
    Invoke-DeskTool tar.exe -xf "$scratch\package\Runtime\Android\arcore_client.aar" -C $core
    Copy-Item -LiteralPath "$core\jni" -Destination "$payload\lib" -Recurse

    Write-Host '[2/5] Compiling resources and embedding web assets'
    Invoke-DeskTool $aapt2 compile --dir "$android\res" -o "$scratch\app.zip"
    Invoke-DeskTool $aapt2 compile --dir "$core\res" -o "$scratch\arcore.zip"
    Invoke-DeskTool $aapt2 link -I $platform --manifest "$android\AndroidManifest.xml" `
        --debug-mode --java $gen --extra-packages com.google.ar.core -A $assets `
        -o "$scratch\raw.apk" "$scratch\arcore.zip" "$scratch\app.zip"

    Write-Host '[3/5] Compiling Java and converting application and ARCore classes to DEX'
    $sources = @(Get-ChildItem -LiteralPath "$android\src", $gen -File -Filter '*.java' -Recurse |
        ForEach-Object { $_.FullName })
    Invoke-DeskTool "$jdk\javac.exe" -encoding UTF-8 -source 8 -target 8 `
        -bootclasspath "$platform;$tools\core-lambda-stubs.jar" -classpath "$core\classes.jar" `
        -d $classes @sources
    Invoke-DeskTool "$jdk\jar.exe" cf "$scratch\app.jar" -C $classes .
    Invoke-DeskTool "$jdk\java.exe" -cp "$tools\lib\d8.jar" com.android.tools.r8.D8 `
        --min-api 26 --lib $platform --output $payload "$scratch\app.jar" "$core\classes.jar"
    Invoke-DeskTool "$jdk\jar.exe" uf0 "$scratch\raw.apk" -C $payload .
    Invoke-DeskTool "$tools\zipalign.exe" -P 16 4 "$scratch\raw.apk" "$scratch\aligned.apk"

    Write-Host '[4/5] Signing with the local project debug key'
    # Conventional debug-only credentials. Never use this key for a release.
    if (!(Test-Path -LiteralPath $key -PathType Leaf)) {
        Invoke-DeskTool "$jdk\keytool.exe" -genkeypair -keystore $key -storetype PKCS12 `
            -storepass android -keypass android -alias androiddebugkey -keyalg RSA `
            -keysize 2048 -validity 10000 -dname 'CN=DeskPlanner Debug, O=Android, C=US'
    }
    Invoke-DeskTool "$jdk\java.exe" -jar $signer sign --ks $key --ks-key-alias androiddebugkey `
        --ks-pass pass:android --key-pass pass:android --v4-signing-enabled false `
        --out "$scratch\signed.apk" "$scratch\aligned.apk"

    Write-Host '[5/5] Verifying signature, alignment, manifest and packaged files'
    Invoke-DeskTool "$jdk\java.exe" -jar $signer verify --verbose --print-certs "$scratch\signed.apk"
    Invoke-DeskTool "$tools\zipalign.exe" -c -P 16 4 "$scratch\signed.apk"
    Invoke-DeskTool "$tools\aapt.exe" dump badging "$scratch\signed.apk" |
        Select-String '^(package:|sdkVersion:|targetSdkVersion:|launchable-activity:|native-code:)'
    $entries = @(Invoke-DeskTool "$tools\aapt.exe" list "$scratch\signed.apk")
    $expected = @('classes.dex', 'resources.arsc', 'AndroidManifest.xml')
    foreach ($dir in @($assets, "$payload\lib")) {
        $prefix = if ($dir -eq $assets) { 'assets/' } else { 'lib/' }
        foreach ($file in Get-ChildItem -LiteralPath $dir -File -Recurse) {
            $expected += $prefix + $file.FullName.Substring($dir.Length + 1).Replace('\', '/')
        }
    }
    foreach ($entry in $expected) {
        if ($entry -cnotin $entries) { throw "Missing APK entry: $entry" }
    }
    Copy-Item -LiteralPath "$scratch\signed.apk" -Destination $apk -Force
    Write-Host "Verified APK: $apk"
} finally {
    $root = (Resolve-Path -LiteralPath $out).Path
    $temp = (Resolve-Path -LiteralPath $scratch).Path
    if ((Split-Path -Parent $temp) -eq $root -and (Split-Path -Leaf $temp) -match '^[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
