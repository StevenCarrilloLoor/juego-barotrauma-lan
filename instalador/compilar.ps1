# Mete el mod ya compilado (obra\Barotrauma LAN) en el instalador y deja obra\Barotrauma-LAN-Instalar.exe y, para quien
# prefiera copiarlo a mano, obra\Barotrauma-LAN-a-mano.zip. Son los dos archivos que se publican.
#   powershell -NoProfile -ExecutionPolicy Bypass -File instalador\compilar.ps1
# Antes, compilar.ps1 de la raiz: este no compila el mod, usa el que haya.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot
$paquete = Join-Path $raiz 'obra\Barotrauma LAN'
$trabajo = Join-Path $raiz 'obra\instalador'
$exe = Join-Path $raiz 'obra\Barotrauma-LAN-Instalar.exe'
[xml]$datos = Get-Content (Join-Path $raiz 'fuente\Directory.Build.props') -Raw
$version = [string]$datos.Project.PropertyGroup.Version

foreach ($f in 'filelist.xml', 'PluginInfo.xml', 'LEEME.txt', 'Windows\BarotraumaLAN.Cliente.dll', 'Windows\BarotraumaLAN.Servidor.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $paquete $f))) { throw "Falta $f en obra\Barotrauma LAN: ejecuta antes compilar.ps1 de la raiz." }
}
[xml]$lista = Get-Content -LiteralPath (Join-Path $paquete 'filelist.xml') -Raw
if ($lista.ContentPackage.modversion -ne $version) { throw "El mod compilado es el $($lista.ContentPackage.modversion) y la fuente dice ${version}: ejecuta antes compilar.ps1 de la raiz." }

# A mano y no con Compress-Archive: en PowerShell 5.1 escribe las rutas con barras de Windows y la fecha de cada archivo, y el zip sale distinto cada vez.
Add-Type -AssemblyName System.IO.Compression
New-Item -ItemType Directory -Force $trabajo | Out-Null
function Write-ZipDelMod([string]$zip, [string]$delante) {
    $salida = [IO.File]::Create($zip)
    try {
        $archivo = New-Object IO.Compression.ZipArchive($salida, [IO.Compression.ZipArchiveMode]::Create)
        foreach ($f in Get-ChildItem -LiteralPath $paquete -Recurse -File | Sort-Object FullName) {
            $entrada = $archivo.CreateEntry($delante + $f.FullName.Substring($paquete.Length + 1).Replace('\', '/'), [IO.Compression.CompressionLevel]::Optimal)
            $entrada.LastWriteTime = [DateTimeOffset]'2026-01-01T00:00:00Z'
            $bytes = [IO.File]::ReadAllBytes($f.FullName)
            $s = $entrada.Open()
            $s.Write($bytes, 0, $bytes.Length)
            $s.Dispose()
        }
        $archivo.Dispose()
    } finally { $salida.Dispose() }
}
$zip = Join-Path $trabajo 'mod.zip'
Write-ZipDelMod $zip ''
Write-ZipDelMod (Join-Path $raiz 'obra\Barotrauma-LAN-a-mano.zip') 'Barotrauma LAN/'
[IO.File]::WriteAllText((Join-Path $trabajo 'mod.sha256'), (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash)

dotnet build (Join-Path $PSScriptRoot 'Instalador.csproj') -c Release -nologo -v q -clp:NoSummary
if ($LASTEXITCODE -ne 0) { throw 'No compila el instalador.' }
Copy-Item -LiteralPath (Join-Path $raiz 'obra\bin\Instalador\Barotrauma-LAN-Instalar.exe') $exe -Force

# El de verdad, solo y en este equipo, sobre un juego de mentira.
$informe = Join-Path $trabajo 'autoprueba.txt'
$p = Start-Process -FilePath $exe -ArgumentList '--autoprueba', "`"$informe`"" -PassThru -Wait -WindowStyle Hidden
Get-Content -LiteralPath $informe -Encoding UTF8
if ($p.ExitCode -ne 0) { throw 'El instalador no pasa su autoprueba.' }
'Instalador {0} ({1:N0} KB): {2}' -f (Get-Item -LiteralPath $exe).VersionInfo.FileVersion, ((Get-Item -LiteralPath $exe).Length / 1KB), $exe
