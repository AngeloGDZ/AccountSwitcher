# Publica AccountSwitcher en una carpeta fija y crea un acceso en el menú Inicio.
#
# Uso (desde la carpeta de la solución):
#   powershell -ExecutionPolicy Bypass -File .\publish.ps1
#   powershell -ExecutionPolicy Bypass -File .\publish.ps1 -Autocontenido        # no requiere .NET instalado
#   powershell -ExecutionPolicy Bypass -File .\publish.ps1 -Destino "D:\Apps\AccountSwitcher"

param(
    [string]$Destino = "$env:LOCALAPPDATA\Programs\AccountSwitcher",
    [switch]$Autocontenido
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# Cerrar instancias abiertas para poder sobrescribir los .exe
Get-Process AccountSwitcher, AccSwitch -ErrorAction SilentlyContinue | Stop-Process -Force

$modo = if ($Autocontenido) {
    @('--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
} else {
    @('--self-contained', 'false')
}

Write-Host "`n== Publicando Manager ==" -ForegroundColor Cyan
dotnet publish src/AccountSwitcher.Manager -c Release -r win-x64 @modo -o $Destino
if ($LASTEXITCODE) { throw "Falló la publicación del Manager." }

# El CLI va después para que su versión Native AOT reemplace cualquier copia previa
Write-Host "`n== Publicando CLI (Native AOT) ==" -ForegroundColor Cyan
dotnet publish src/AccountSwitcher.Cli -c Release -r win-x64 -o $Destino
if ($LASTEXITCODE) { throw "Falló la publicación del CLI. ¿Está instalada la carga 'Desarrollo para el escritorio con C++'?" }

# Restos que no se necesitan para ejecutar
Remove-Item "$Destino\*.pdb" -ErrorAction SilentlyContinue
Remove-Item "$Destino\AccSwitch.dll", "$Destino\AccSwitch.runtimeconfig.json", "$Destino\AccSwitch.deps.json" -ErrorAction SilentlyContinue

# Acceso directo del Manager en el menú Inicio
$ws = New-Object -ComObject WScript.Shell
$lnk = $ws.CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\AccountSwitcher.lnk")
$lnk.TargetPath = "$Destino\AccountSwitcher.exe"
$lnk.WorkingDirectory = $Destino
$lnk.Save()

Write-Host "`nListo. Instalado en: $Destino" -ForegroundColor Green
Write-Host "Abre 'AccountSwitcher' desde el menú Inicio y vuelve a crear los accesos directos de tus juegos."
