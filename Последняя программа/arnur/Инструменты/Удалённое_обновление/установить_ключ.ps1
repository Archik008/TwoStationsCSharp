# Вход по ключу на компьютер со станциями (шаг 2, один раз на каждый компьютер).
# Запускать на компьютере, С КОТОРОГО обновляем:
#   powershell -ExecutionPolicy Bypass -File установить_ключ.ps1 503@192.168.8.75
# Пароль пользователя того компьютера спросит один раз — дальше ssh/scp заходят без пароля, по ключу
# %USERPROFILE%\.ssh\trenazher_ed25519 (создаётся сам при первом запуске; без парольной фразы — только для локальной сети).
# На том компьютере ключ дописывается: у администратора — в C:\ProgramData\ssh\administrators_authorized_keys
# (так требует OpenSSH для Windows), у обычного пользователя — в %USERPROFILE%\.ssh\authorized_keys.

param([Parameter(Mandatory = $true)][string]$Pc)   # пользователь@IP, например 503@192.168.8.75

$ErrorActionPreference = 'Stop'
$key = Join-Path $HOME '.ssh\trenazher_ed25519'

if (-not (Test-Path $key)) {
    New-Item -ItemType Directory -Force (Split-Path $key) | Out-Null
    # через cmd: Windows PowerShell 5.1 не передаёт программам пустой аргумент (-N "")
    cmd /c "ssh-keygen -t ed25519 -q -N `"`" -C trenazher -f `"$key`""
    if (-not (Test-Path $key)) { Write-Host 'Не удалось создать ключ (ssh-keygen).' -ForegroundColor Red; exit 1 }
    Write-Host "Создан ключ $key"
}
$pub = (Get-Content "$key.pub" -Raw).Trim()

# что выполнить на том компьютере (PowerShell; передаётся закодированным — без проблем с кавычками)
$remote = @"
`$k = '$pub'
`$adm = [bool]((whoami /groups) -match 'S-1-5-32-544')
if (`$adm) { `$f = Join-Path `$env:ProgramData 'ssh\administrators_authorized_keys' }
else { `$d = Join-Path `$env:USERPROFILE '.ssh'; New-Item -ItemType Directory -Force `$d | Out-Null; `$f = Join-Path `$d 'authorized_keys' }
if (-not ((Test-Path `$f) -and ((Get-Content `$f) -contains `$k))) { Add-Content -Path `$f -Value `$k -Encoding Ascii }
if (`$adm) { icacls `$f /inheritance:r /grant '*S-1-5-32-544:F' /grant '*S-1-5-18:F' | Out-Null }
'KEY-OK ' + `$f
"@
$b64 = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($remote))

Write-Host "Подключение к $Pc — введите пароль пользователя того компьютера (символы при вводе не видны)."
$out = ssh -o StrictHostKeyChecking=accept-new $Pc "powershell -NoProfile -NonInteractive -EncodedCommand $b64"
$out | Where-Object { $_ -notmatch '^#< CLIXML' } | ForEach-Object { Write-Host $_ }
if (-not ($out -match '^KEY-OK')) { Write-Host 'Ключ не установлен — см. сообщения выше.' -ForegroundColor Red; exit 1 }

# проверка: вход по ключу, без пароля
$who = ssh -i $key -o BatchMode=yes -o ConnectTimeout=8 $Pc whoami 2>&1
if ($LASTEXITCODE -eq 0) { Write-Host "Готово: вход по ключу работает ($who)." -ForegroundColor Green }
else { Write-Host "Ключ записан, но вход по ключу не прошёл: $who" -ForegroundColor Red; exit 1 }
