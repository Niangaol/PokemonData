#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""为 run_all.ps1 启动一个共享的夹具后端（5000 端口）。

用法: python tests/start_backend.py <pidfile> <tmpfile>
  生成夹具数据根 → 起后端 → 等待就绪 → 写入 pid 与临时目录路径。
  端口被占用时退出码 2。
"""
import os
import subprocess
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import smoke_api as s  # noqa: E402


def main():
    pidfile, tmpfile = sys.argv[1], sys.argv[2]
    if s.port_in_use():
        print("PORT_IN_USE")
        return 2
    dotnet = s.find_dotnet()
    subprocess.run([dotnet, "build", s.WEB_DIR, "-c", "Debug", "--nologo", "-v", "q"],
                   check=True, capture_output=True)
    tmp = tempfile.mkdtemp(prefix="pokemondex-run-")
    s.create_fixture(os.path.join(tmp, "data"))
    env = os.environ.copy()
    env["POKEMON_DATA_DIR"] = os.path.join(tmp, "data")
    env["POKEMON_DB_PATH"] = os.path.join(tmp, "run.db")
    env["ASPNETCORE_ENVIRONMENT"] = "Production"
    proc = subprocess.Popen([dotnet, s.WEB_DLL], cwd=tmp, env=env,
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    if not s.wait_backend():
        print("BACKEND_NOT_READY")
        return 3
    with open(pidfile, "w") as f:
        f.write(str(proc.pid))
    with open(tmpfile, "w") as f:
        f.write(tmp)
    print(f"backend ready (pid {proc.pid})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
