# AccountSwitcher

Cambia la sesión iniciada en **Steam** y **Epic Games** entre cuentas guardadas, y permite marcar juegos
para que se abran siempre con una cuenta concreta.

**Diseño: cero procesos en segundo plano.** Nada queda corriendo en reposo (0 MB, 0 % CPU).
Los accesos directos ejecutan `AccSwitch.exe`, que cambia la cuenta, lanza el juego y se cierra.

---

## Estructura

```
AccountSwitcher.sln
Directory.Build.props              ← .NET 8, net8.0-windows, nullable
src/
├── AccountSwitcher.Core/          ← librería: toda la lógica (compatible con Native AOT)
│   ├── Models/                    Account, GameProfile, InstalledGame, AppConfig
│   ├── Abstractions/              ILauncherProvider (contrato por launcher)
│   ├── Providers/Steam/           registro + loginusers.vdf
│   ├── Providers/Epic/            respaldo/restauración de GameUserSettings.ini
│   ├── Vdf/                       parser/escritor del formato KeyValues de Valve
│   ├── Storage/                   config.json (source-gen JSON) + SecureVault (DPAPI)
│   ├── Games/                     GameScanner: juegos instalados de Steam y Epic
│   ├── Services/                  SwitcherService: orquesta todo
│   └── Util/                      rutas, procesos, escritura atómica, log
├── AccountSwitcher.Cli/           ← AccSwitch.exe: sin ventana, Native AOT, efímero
└── AccountSwitcher.Manager/       ← AccountSwitcher.exe: ventana WPF para configurar
```

| Proyecto | Tecnología | Por qué |
|---|---|---|
| Core | C# 12 / .NET 8, `IsAotCompatible` | Una sola lógica para CLI y UI. Sin reflexión para que el CLI compile con AOT. |
| Cli | .NET 8 **Native AOT**, `WinExe` | Arranca en ~10–30 ms, unos pocos MB de RAM y se cierra al terminar. No abre consola. |
| Manager | **WPF** (.NET 8) | Solo se abre para configurar y se cierra del todo. Tiene el COM para crear .lnk. |

Datos del usuario en `%APPDATA%\AccountSwitcher\`:
- `config.json`: cuentas, perfiles de juegos y ajustes
- `vault\epic\*.bin`: tokens de Epic cifrados con DPAPI (solo tu usuario de Windows puede leerlos)
- `logs\AAAA-MM.log`

---

## Requisitos para desarrollar

- Windows 10/11
- **Visual Studio 2022** (cargas de trabajo ".NET desktop development" y **"Desktop development with C++"**,
  que Native AOT necesita para enlazar) o el SDK de .NET 8 + JetBrains Rider / VS Code con C# Dev Kit.
- .NET 8 SDK

## Compilar y publicar

```powershell
# Desarrollo
dotnet build

# Publicación: ambos ejecutables en la MISMA carpeta (el Manager busca AccSwitch.exe a su lado)
dotnet publish src/AccountSwitcher.Cli     -c Release -r win-x64 -o publish
dotnet publish src/AccountSwitcher.Manager -c Release -r win-x64 --self-contained false -o publish
```

## Uso del CLI

```powershell
AccSwitch list
AccSwitch save   epic --name "Principal"         # guarda la sesión de Epic iniciada ahora
AccSwitch switch steam micuenta                   # cambia de cuenta en Steam
AccSwitch launch steam-730                        # perfil de juego (lo usan los accesos directos)
AccSwitch launch steam:730 --account smurf        # juego puntual con una cuenta
AccSwitch launch epic:Fortnite --account "Cuenta 2"
```

Si ya estás en la cuenta correcta y el launcher está abierto, **no se reinicia nada**: solo lanza el juego.

## Primer uso

1. **Steam:** inicia sesión una vez en cada cuenta con "Recordarme" activado.
   Luego, en el Manager, pulsa **Importar cuentas de Steam**.
2. **Epic:** inicia sesión con "Recordarme", escribe un nombre y pulsa **Guardar sesión actual de Epic**.
   Para la siguiente cuenta: cierra sesión en Epic, entra con la otra y repite.
3. **Juegos:** pestaña Juegos → **Buscar juegos instalados** → elige juego y cuenta →
   **Asignar y crear acceso directo**.

---

## Hoja de ruta: todas las opciones a desarrollar

### Fase 1: MVP (incluido en el esqueleto, falta probar en Windows)
- [x] Parser/escritor de VDF
- [x] Steam: detectar cuentas recordadas, cambiar (registro + loginusers.vdf), cierre limpio con `-shutdown`
- [x] Steam: lanzar con `-silent` y `-applaunch <appid>` en un solo arranque
- [x] Epic: guardar/restaurar sesión cifrada con DPAPI y refrescar el token de la cuenta saliente
- [x] Epic: lanzar juego por protocolo `com.epicgames.launcher://apps/<AppName>?action=launch`
- [x] Detección de juegos (Steam `appmanifest_*.acf`, Epic `Manifests\*.item`)
- [x] Perfiles juego → cuenta y accesos directos en el escritorio
- [x] CLI sin ventana, con errores en MessageBox y log a archivo
- [ ] **Probar todo en una máquina real** (Steam y Epic cambian formatos con sus actualizaciones)

### Fase 2: Robustez
- [ ] Epic: reemplazar solo la sección `[RememberMe]` del .ini en vez del archivo completo
- [ ] Epic: detectar la cuenta activa (registro `Identifiers\AccountId`) para no depender del último cambio
- [ ] Epic: validar que el token no esté vacío antes de guardar y avisar si caducó
- [ ] Epic: soporte del formato `Namespace:CatalogItemId:AppName` para juegos que lo requieran
- [ ] Steam: fallback de la ruta vía `HKLM\SOFTWARE\WOW6432Node\Valve\Steam`
- [ ] Steam: opción de modo offline por cuenta (`WantsOfflineMode`)
- [ ] Bloqueo entre instancias (`Mutex` con nombre) para evitar dos cambios simultáneos
- [ ] Migraciones de `config.json` según `SchemaVersion`
- [ ] Rotación de logs y respaldos `.bak`
- [ ] Tests unitarios (xUnit) para el parser VDF, SwitcherService y providers con un sistema de archivos falso

### Fase 3: Comodidad de uso
- [ ] Pestaña Ajustes: rutas manuales, `-silent`, timeout, carpeta destino de los accesos directos
- [ ] Accesos directos también en el **menú Inicio** (ya existe `CreateStartMenuShortcut`)
- [ ] Iconos para juegos de Steam (`appcache\librarycache` o `steam\games\*.ico`)
- [ ] Avatares de cuentas de Steam (`config\avatarcache\<steamid64>.png`)
- [ ] Accesos directos "solo cambiar cuenta" (`AccSwitch switch steam X`) para anclar a la barra de tareas
- [ ] **Jump List** de Windows en el icono del Manager con las cuentas (cambio con clic derecho, sin proceso residente)
- [ ] "Reemplazar accesos directos existentes" del juego por los de AccSwitch
- [ ] Notificación toast al terminar un cambio
- [ ] Pasar el Manager a MVVM (CommunityToolkit.Mvvm) y estilo moderno (WPF-UI o ModernWpf)
- [ ] Idiomas (es/en) con archivos `.resx`

### Fase 4: Más launchers (un `ILauncherProvider` nuevo cada uno)
- [ ] GOG Galaxy
- [ ] Battle.net
- [ ] Ubisoft Connect
- [ ] EA App
- [ ] Riot Client

### Fase 5: Opcionales (rompen la regla de "cero residente": siempre desactivados por defecto)
- [ ] Bandeja del sistema + atajos globales (`RegisterHotKey`) en un ejecutable Win32 + AOT aparte
- [ ] Cambio automático al abrir el juego desde el propio launcher (ETW/WMI): más consumo y más frágil

### Distribución
- [ ] Instalador: **Inno Setup** o **WiX** (o MSIX para la Microsoft Store)
- [ ] Actualizaciones automáticas: **Velopack**
- [ ] Firma de código (evita avisos de SmartScreen)
- [ ] CI en GitHub Actions (`windows-latest`): build, tests y publicación de releases

---

## Notas importantes

- **No se guardan contraseñas**, solo los tokens de "Recordarme" que ya genera cada launcher.
- No se tocan los juegos ni la memoria de los procesos: los antitrampas no tienen nada que detectar.
- Cambiar entre **tus propias** cuentas está permitido; compartir cuentas con otras personas puede violar los términos de servicio.
- Referencia útil: [TcNo Account Switcher](https://github.com/TCNOco/TcNo-Acc-Switcher) (open source, mismo enfoque).
