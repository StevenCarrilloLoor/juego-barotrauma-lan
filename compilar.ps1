# Compila el mod y deja el paquete listo en obra\Barotrauma LAN (la carpeta que va a LocalMods del juego).
#   powershell -NoProfile -ExecutionPolicy Bypass -File compilar.ps1
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$paquete = Join-Path $raiz 'obra\Barotrauma LAN'
[xml]$datos = Get-Content (Join-Path $raiz 'fuente\Directory.Build.props') -Raw
$version = $datos.Project.PropertyGroup.Version
$juego = $datos.Project.PropertyGroup.JuegoReferencia + '.0'

foreach ($parte in 'Cliente', 'Servidor') {
    dotnet build (Join-Path $raiz "fuente\$parte\BarotraumaLAN.$parte.csproj") -c Release -nologo -v q -clp:NoSummary
    if ($LASTEXITCODE -ne 0) { throw "No compila la parte: $parte" }
}

if (Test-Path $paquete) { Get-ChildItem $paquete -Recurse -File | Remove-Item -Force }
New-Item -ItemType Directory -Force (Join-Path $paquete 'Windows'), (Join-Path $paquete 'Textos') | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$lista = [IO.File]::ReadAllText((Join-Path $raiz 'paquete\filelist.xml')).Replace('%VERSION%', $version).Replace('%JUEGO%', $juego)
[IO.File]::WriteAllText((Join-Path $paquete 'filelist.xml'), $lista, $utf8)
Copy-Item (Join-Path $raiz 'paquete\PluginInfo.xml') $paquete
$leeme = [IO.File]::ReadAllText((Join-Path $raiz 'paquete\LEEME.txt')).Replace('%VERSION%', $version).Replace('%JUEGO%', $juego)
[IO.File]::WriteAllText((Join-Path $paquete 'LEEME.txt'), $leeme, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item (Join-Path $raiz 'paquete\Textos\*.xml') (Join-Path $paquete 'Textos')
# El espanol de Espana sale del latinoamericano: los textos valen para los dos y asi hay una sola fuente.
$es = [IO.File]::ReadAllText((Join-Path $raiz 'paquete\Textos\LatinamericanSpanish.xml'))
$es = $es -replace 'language="Latinamerican Spanish"', 'language="Castilian Spanish"' -replace 'translatedname="[^"]*"', 'translatedname="Castellano"'
[IO.File]::WriteAllText((Join-Path $paquete 'Textos\CastilianSpanish.xml'), $es, $utf8)
foreach ($parte in 'Cliente', 'Servidor') {
    Copy-Item (Join-Path $raiz "obra\bin\BarotraumaLAN.$parte\BarotraumaLAN.$parte.dll") (Join-Path $paquete 'Windows')
}
Get-ChildItem $paquete -Recurse -File | ForEach-Object { '{0,8}  {1}' -f $_.Length, $_.FullName.Substring($paquete.Length + 1) }
"Paquete $version para Barotrauma ${juego}: $paquete"
