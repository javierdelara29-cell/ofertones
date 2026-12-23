# Crea (o quita, con -Quitar) la tarea de Windows que recoge los precios cada cierto tiempo.
param([switch]$Quitar)
$ErrorActionPreference = 'Stop'
$nombre = 'Ofertones'

if ($Quitar) {
    Unregister-ScheduledTask -TaskName $nombre -Confirm:$false
    Write-Output 'Tarea quitada. Los precios guardados siguen en la carpeta datos.'
    exit 0
}

$cfg = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fuentes.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
$guion = Join-Path $PSScriptRoot 'recopilar.ps1'
# conhost --headless evita que asome una ventana negra en cada pasada.
$accion = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\conhost.exe" `
    -Argument "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$guion`""
$cada = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(2) -RepetitionInterval (New-TimeSpan -Minutes $cfg.minutosEntrePasadas)
$ajustes = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -RunOnlyIfNetworkAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 55)
Register-ScheduledTask -TaskName $nombre -Action $accion -Trigger $cada -Settings $ajustes -Force `
    -Description 'Recoge precios de tecnologia y fitness para Ofertones.html y OfertonesFit.html' | Out-Null
Write-Output "Tarea creada: una pasada cada $($cfg.minutosEntrePasadas) minutos con la sesion iniciada."
