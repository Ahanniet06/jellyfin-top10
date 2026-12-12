$ErrorActionPreference = 'Stop'
$root = Join-Path $PWD 'windows-smoke'
New-Item -ItemType Directory -Force $root | Out-Null
$serverZip = Join-Path $root 'server.zip'
Invoke-WebRequest -Uri 'https://ams1.mirror.jellyfin.org/main/files/server/windows/latest-stable/amd64/jellyfin_12.4-amd64.zip' -OutFile $serverZip
Expand-Archive $serverZip (Join-Path $root 'server') -Force
$exe = Get-ChildItem (Join-Path $root 'server') -Recurse -Filter 'jellyfin.exe' | Select-Object -First 1
if (!$exe) { throw 'Jellyfin executable missing' }
$data = Join-Path $root 'data'
$plugins = Join-Path $data 'plugins'
New-Item -ItemType Directory -Force $plugins | Out-Null
$baseUrl = 'http://127.0.0.1:8096'
$script:proc = $null
$script:token = $null
$pluginGuid = 'f605f532-27bf-47b6-899b-5ca54c160a02'
$repository = 'https://raw.githubusercontent.com/Ahanniet06/jellyfin-top10/main/manifest.json'
$client = 'MediaBrowser Client="Top10 Windows CI", Device="CI", DeviceId="top10-win-ci", Version="1.0"'
function Api($path, $method='GET', $body=$null) {
  $auth = $client
  if ($script:token) { $auth += ', Token="' + $script:token + '"' }
  $params = @{Uri=($baseUrl+$path);Method=$method;Headers=@{Authorization=$auth};TimeoutSec=30}
  if ($null -ne $body) { $params.ContentType='application/json';$params.Body=(ConvertTo-Json -InputObject $body -Depth 10 -Compress) }
  Invoke-RestMethod @params
}
function Start-Server($label) {
  $script:proc = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -ArgumentList @('--datadir', ('"'+$data+'"')) -RedirectStandardOutput (Join-Path $root "$label.stdout.log") -RedirectStandardError (Join-Path $root "$label.stderr.log") -PassThru
  for ($i=0; $i -lt 120; $i++) {
    if ($script:proc.HasExited) { throw "Jellyfin exited during $label" }
    try { if ((Invoke-WebRequest "$baseUrl/health" -TimeoutSec 3).Content -eq 'Healthy') { return } } catch {}
    Start-Sleep -Seconds 2
  }
  throw "Health check timed out: $label"
}
function Stop-Server {
  if ($script:proc -and !$script:proc.HasExited) {
    if ($script:token) { try { Api '/System/Shutdown' 'POST' | Out-Null } catch {} }
    if (!$script:proc.WaitForExit(20000)) { Stop-Process -Id $script:proc.Id -Force; $script:proc.WaitForExit() }
  }
  $script:proc = $null
}
function Login {
  $script:token = $null
  $result = Api '/Users/AuthenticateByName' 'POST' @{Username='Top10WindowsCI';Pw=$password}
  $script:token = $result.AccessToken
}
function Install-Version($version) {
  $encoded=[uri]::EscapeDataString($repository)
  Api "/Packages/Installed/Top%2010?assemblyGuid=$pluginGuid&version=$version&repositoryUrl=$encoded" 'POST' | Out-Null
  for($i=0;$i -lt 60;$i++){
    $entries=@(Api '/Plugins' | Where-Object { $_.Id -eq $pluginGuid -and $_.Version -eq $version })
    $dll=Get-ChildItem $plugins -Recurse -Filter 'Jellyfin.Plugin.Top10.dll' | Where-Object { $_.DirectoryName.EndsWith("_$version") } | Select-Object -First 1
    if($entries.Count -gt 0 -and $dll){Write-Host "Catalog installed $version";return}
    Start-Sleep -Seconds 2
  }
  throw "Catalog installation timed out: $version"
}
function Assert-Version($version) {
  $entries = @(Api '/Plugins' | Where-Object { $_.Id -eq $pluginGuid })
  $entries | Select-Object Name,Version,Status | Format-Table | Out-String | Write-Host
  Get-ChildItem $plugins -Directory | Select-Object Name | Format-Table | Out-String | Write-Host
  $active = @($entries | Where-Object { $_.Version -eq $version -and $_.Status -eq 'Active' })
  if ($active.Count -ne 1) { throw "Expected one active Top 10 version $version" }
  $result = Api '/Top10/Items'
  if ($null -eq $result.Items) { throw 'Ranking API missing Items' }
  Write-Host "PASS: Windows Jellyfin loaded $version and authenticated ranking API responds"
}
$password = [guid]::NewGuid().ToString()
try {
  Start-Server 'setup'
  Api '/Startup/User' | Out-Null
  Api '/Startup/User' 'POST' @{Name='Top10WindowsCI';Password=$password} | Out-Null
  Api '/Startup/Complete' 'POST' | Out-Null
  Login
  Api '/Repositories' 'POST' @(@{Name='Top10';Url=$repository;Enabled=$true}) | Out-Null
  Install-Version '1.2.0.0'
  Stop-Server
  Start-Server 'old'
  Login
  Assert-Version '1.2.0.0'
  Install-Version '1.3.0.0'
  Stop-Server
  Start-Server 'upgrade'
  Login
  Assert-Version '1.3.0.0'
  $config=Api '/Top10/Settings'
  if($config.MovieCount -ne 10){throw 'Settings defaults unavailable'}
  $config.MovieCount=15
  $config.AutoRefresh=$false
  Api '/Top10/Settings' 'POST' $config | Out-Null
  Stop-Server
  Start-Server 'restart'
  Login
  Assert-Version '1.3.0.0'
  if((Api '/Top10/Settings').MovieCount -ne 15){throw 'Settings not persisted after restart'}
  Write-Host 'PASS: Windows catalog upgrade and settings persistence'
} finally {
  Stop-Server
  Get-ChildItem $root -Filter '*.log' | ForEach-Object { Write-Host "=== $($_.Name) ==="; Get-Content $_.FullName -Tail 160 }
}
