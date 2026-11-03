@echo off
chcp 65001 >nul
rem PokemonDex 开发启动：后端 5000 + Vite 5173（各开一个窗口）
rem 单进程运行：先 cd web-frontend && npm run build，再直接启动后端，访问 http://127.0.0.1:5000
setlocal
set "ROOT=%~dp0"
set "DATA=%ROOT%pokemon-dataset-zh-main\pokemon-dataset-zh-main\data"
set "DOTNET=%LOCALAPPDATA%\dotnet\dotnet.exe"
if not exist "%DOTNET%" set "DOTNET=dotnet"

cd /d "%ROOT%"
start "PokemonDex Backend (5000)" cmd /k "set POKEMON_DATA_DIR=%DATA%&& "%DOTNET%" run --project src\PokemonDex.Web"
start "PokemonDex Frontend (5173)" cmd /k "cd /d "%ROOT%web-frontend"&& npm run dev -- --host 127.0.0.1 --port 5173"

echo.
echo 后端: http://127.0.0.1:5000
echo 前端: http://127.0.0.1:5173
echo 关闭两个弹窗即可停止服务。
endlocal
