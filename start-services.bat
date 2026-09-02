@echo off
chcp 65001 >nul
rem PokemonDex 一键启动：后端(5000) + 前端(5173)，各开一个独立窗口
rem 关闭对应窗口或按 Ctrl+C 即可停止对应服务

cd /d D:\AgentPrograms\PokemonData

start "PokemonDex 后端(5000)" cmd /k "set POKEMON_DATA_DIR=D:\AgentPrograms\PokemonData\pokemon-dataset-zh-main\pokemon-dataset-zh-main\data&& %LOCALAPPDATA%\dotnet\dotnet.exe run --project src\PokemonDex.Web"

start "PokemonDex 前端(5173)" cmd /k "cd /d D:\AgentPrograms\PokemonData\web-frontend&& npm run dev -- --host 127.0.0.1 --port 5173"

echo 两个服务窗口已启动，浏览器访问 http://127.0.0.1:5173
