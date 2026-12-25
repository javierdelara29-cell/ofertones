@echo off
title Ofertones
echo Leyendo las tiendas de tecnologia y de fitness. Tarda unos cinco minutos...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0motor\recopilar.ps1" -Todo -MinutosHistorico 0 -Esperar
echo.
echo Listo. La pagina se pone al dia sola en menos de un minuto.
pause
