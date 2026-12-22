@echo off
title Ofertones
echo Leyendo las tiendas. Tarda alrededor de un minuto...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0motor\recopilar.ps1" -MinutosHistorico 0
echo.
echo Listo. La pagina se pone al dia sola en menos de un minuto.
pause
