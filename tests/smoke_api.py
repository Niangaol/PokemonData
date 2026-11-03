#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""API 冒烟测试（L5）：生成小型夹具数据根，起真实后端进程，打关键端点断言。

用法:
  python tests/smoke_api.py             # 自管模式：自动构建、启动、停止后端
  python tests/smoke_api.py --attached  # 附加模式：后端已在 5000 运行（run_all.ps1 使用）

夹具与 src/PokemonDex.Web.Tests 的 WebFixture 同构：9 只宝可梦 + 11 个招式。
"""
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WEB_DIR = os.path.join(REPO, "src", "PokemonDex.Web")
WEB_DLL = os.path.join(WEB_DIR, "bin", "Debug", "net8.0", "PokemonDex.Web.dll")
BASE = "http://localhost:5000"

sys.stdout.reconfigure(encoding="utf-8", errors="replace")

PASS, FAIL = 0, 0

# 1x1 透明 PNG
PNG = bytes.fromhex(
    "89504e470d0a1a0a0000000d494844520000000100000001080600000"
    "01f15c4890000000d49444154789c626001000000ffff030000060005"
    "57bfabd40000000049454e44ae426082"
)

MONS = [
    (1, "妙蛙种子", "フシギダネ", "Bulbasaur", ["草", "毒"], 1, 45, 49, 49, 65, 65, 45),
    (2, "妙蛙草", "フシギソウ", "Ivysaur", ["草", "毒"], 1, 60, 62, 63, 80, 80, 60),
    (3, "妙蛙花", "フシギバナ", "Venusaur", ["草", "毒"], 1, 80, 82, 83, 100, 100, 80),
    (4, "小火龙", "ヒトカゲ", "Charmander", ["火"], 1, 39, 52, 43, 60, 50, 65),
    (7, "杰尼龟", "ゼニガメ", "Squirtle", ["水"], 1, 44, 48, 65, 50, 64, 43),
    (25, "皮卡丘", "ピカチュウ", "Pikachu", ["电"], 1, 35, 55, 40, 50, 50, 90),
    (51, "三地鼠", "ダグトリオ", "Dugtrio", ["地面"], 1, 35, 100, 50, 30, 30, 50),
    (150, "超梦", "ミュウツー", "Mewtwo", ["超能力"], 1, 106, 110, 90, 154, 90, 130),
    (152, "菊草叶", "チコリータ", "Chikorita", ["草"], 2, 45, 49, 65, 49, 65, 45),
]

MOVES = [
    (1, "拍击", "一般", "物理", "40", "100"),
    (31, "连击", "一般", "物理", "25", "85"),
    (33, "撞击", "一般", "物理", "40", "100"),
    (53, "喷射火焰", "火", "特殊", "90", "100"),
    (57, "冲浪", "水", "特殊", "90", "100"),
    (79, "飞叶快刀", "草", "物理", "55", "95"),
    (85, "十万伏特", "电", "特殊", "90", "100"),
    (89, "猛撞", "一般", "物理", "90", "85"),
    (106, "变硬", "一般", "变化", "—", "—"),
    (200, "地震", "地面", "物理", "100", "100"),
    (411, "龙之波动", "龙", "特殊", "85", "100"),
]


def check(name, ok, detail=""):
    global PASS, FAIL
    mark = "PASS" if ok else "FAIL"
    print(f"  [{mark}] {name}" + (f"  ({detail})" if detail and not ok else ""))
    if ok:
        PASS += 1
    else:
        FAIL += 1
    return ok


def get_json(path):
    with urllib.request.urlopen(BASE + path, timeout=20) as r:
        return r.status, json.loads(r.read().decode("utf-8"))


def post_json(path, payload=None):
    data = json.dumps(payload or {}).encode("utf-8")
    req = urllib.request.Request(BASE + path, data=data,
                                 headers={"Content-Type": "application/json"}, method="POST")
    with urllib.request.urlopen(req, timeout=20) as r:
        body = r.read().decode("utf-8")
        return r.status, json.loads(body) if body.strip() else {}


def post_status(path, payload=None):
    data = json.dumps(payload or {}).encode("utf-8")
    req = urllib.request.Request(BASE + path, data=data,
                                 headers={"Content-Type": "application/json"}, method="POST")
    try:
        with urllib.request.urlopen(req, timeout=20) as r:
            return r.status
    except urllib.error.HTTPError as e:
        return e.code


def create_fixture(root):
    os.makedirs(os.path.join(root, "pokemon"), exist_ok=True)
    os.makedirs(os.path.join(root, "pokedex"), exist_ok=True)
    os.makedirs(os.path.join(root, "images", "home"), exist_ok=True)
    os.makedirs(os.path.join(root, "images", "official"), exist_ok=True)

    for no, zh, ja, en, types, gen, hp, atk, df, spa, spd, spe in MONS:
        mon = {
            "name_zh": zh, "name_ja": ja, "name_en": en,
            "pokedex_id": f"{no:04d}",
            "description": f"{zh}（{en}）是{gen}世代登场的宝可梦。",
            "profile": f"{zh}的简介。",
            "forms": [{"name": zh, "types": types, "height": "1.0m", "weight": "10.0kg",
                       "image": f"{no:04d}-{zh}.png"}],
            "stats": [{"form": "一般", "data": {"hp": str(hp), "attack": str(atk), "defense": str(df),
                                                "sp_attack": str(spa), "sp_defense": str(spd), "speed": str(spe)}}],
            "type_effectiveness": [], "evolution_chains": [],
            "pokedex_entries": [{"name": "第一世代",
                                 "versions": [{"name": "红", "group": "红/绿", "text": f"{zh}的图鉴描述。"}]}],
            "learnable_moves": [{"form": "一般", "data": [
                {"level": "1", "name": "撞击", "type": "一般", "category": "物理",
                 "power": "40", "accuracy": "100", "pp": "35"}]}],
            "machine_moves": [], "egg_moves": [],
            "home_images": [{"name": zh, "image": f"{no:04d}-{zh}.png", "shiny": f"{no:04d}-{zh}-shiny.png"}],
        }
        with open(os.path.join(root, "pokemon", f"{no:04d}-{zh}.json"), "w", encoding="utf-8") as f:
            json.dump(mon, f, ensure_ascii=False)
        for sub in ("home", "official"):
            with open(os.path.join(root, "images", sub, f"{no:04d}-{zh}.png"), "wb") as f:
                f.write(PNG)

    with open(os.path.join(root, "pokedex", "national.json"), "w", encoding="utf-8") as f:
        json.dump([{"id": f"{m[0]:04d}", "name": m[1], "types": m[4], "gen": m[5]} for m in MONS], f, ensure_ascii=False)
    with open(os.path.join(root, "simple_pokedex.json"), "w", encoding="utf-8") as f:
        json.dump([{"index": f"{m[0]:04d}", "name_zh": m[1], "name_jp": m[2], "name_en": m[3]} for m in MONS], f, ensure_ascii=False)
    with open(os.path.join(root, "move_list.json"), "w", encoding="utf-8") as f:
        json.dump([{"id": str(no), "name_zh": zh, "name_jp": zh, "name_en": zh, "type": t,
                    "category": c, "power": p, "accuracy": a, "pp": "20",
                    "description": zh, "generation": 1} for no, zh, t, c, p, a in MOVES], f, ensure_ascii=False)
    with open(os.path.join(root, "ability_list.json"), "w", encoding="utf-8") as f:
        json.dump([{"id": "001", "name_zh": "茂盛", "name_ja": "しんりょく", "name_en": "Overgrow",
                    "description": "HP减少时草属性招式威力提高。", "common_count": 25, "hidden_count": 3,
                    "generation": 3, "caption": ""}], f, ensure_ascii=False)
    with open(os.path.join(root, "item_list.json"), "w", encoding="utf-8") as f:
        json.dump([{"type": "category", "name": "道具", "children": [{"type": "item", "name_zh": "伤药",
                    "name_ja": "キズぐすり", "name_en": "Potion", "description": "回复20HP。", "icon": "伤药.png"}]}], f, ensure_ascii=False)


def find_dotnet():
    candidate = os.path.join(os.environ.get("LOCALAPPDATA", ""), "dotnet", "dotnet.exe")
    if os.path.exists(candidate):
        return candidate
    return "dotnet"  # PATH 上的可能没有 SDK，仅供 attached 模式外的兜底


def port_in_use(port=5000):
    with socket.socket() as s:
        return s.connect_ex(("127.0.0.1", port)) == 0


def wait_backend(timeout=180):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            with urllib.request.urlopen(BASE + "/api/settings/status", timeout=3):
                return True
        except (urllib.error.URLError, ConnectionError, OSError):
            time.sleep(0.5)
    return False


def run_checks():
    # 1 状态：导入计数
    st, body = get_json("/api/settings/status")
    check("GET /api/settings/status 200 且 pokemonCount=9",
          st == 200 and body.get("pokemonCount") == 9, f"status={st} body={body}")

    # 2 列表
    st, body = get_json("/api/pokemon?pageSize=100")
    check("GET /api/pokemon 返回 9 只", st == 200 and body.get("total") == 9, f"total={body.get('total')}")

    # 3 详情 + 种族值非零回归
    st, body = get_json("/api/pokemon/1")
    stats = (body.get("stats") or [{}])[0]
    check("GET /api/pokemon/1 详情与种族值(45/318)",
          st == 200 and body.get("summary", {}).get("nameZh") == "妙蛙种子"
          and stats.get("hp") == 45 and stats.get("total") == 318,
          f"stats={stats}")

    # 4 收藏
    st, body = post_json("/api/pokemon/25/favorite")
    check("POST /api/pokemon/25/favorite → true",
          st == 200 and body.get("isFavorite") is True, f"body={body}")
    st, body = get_json("/api/pokemon/favorites")
    check("GET /api/pokemon/favorites 命中 1 只", st == 200 and body.get("total") == 1)
    post_json("/api/pokemon/25/favorite")  # 还原

    # 5 图片
    with urllib.request.urlopen(BASE + "/api/pokemon/1/image", timeout=20) as r:
        check("GET /api/pokemon/1/image 返回 PNG", r.status == 200
              and r.headers.get("Content-Type") == "image/png")

    # 6 静态图片目录
    img_path = "/assets/images/official/" + urllib.parse.quote("0001-妙蛙种子.png")
    with urllib.request.urlopen(BASE + img_path, timeout=20) as r:
        check("GET /assets/images 静态映射可用", r.status == 200)

    # 7 标签
    post_json("/api/tags", {"name": "冒烟"})
    post_json("/api/tags/pokemon/150", {"names": ["冒烟"]})
    st, body = get_json("/api/tags/pokemon/150")
    check("标签写入并读回", st == 200 and body == ["冒烟"], f"body={body}")

    # 8 备注
    post_json("/api/notes/1", {"note": "冒烟备注"})
    with urllib.request.urlopen(BASE + "/api/notes/1", timeout=20) as r:
        check("备注写入并读回", r.status == 200 and r.read().decode("utf-8").strip('"') == "冒烟备注")

    # 9 聊天历史
    st, body = post_json("/api/chat/history", {"messages": [{"role": "user", "content": "hi"}]})
    st, body = get_json("/api/chat/history")
    check("聊天历史保存与读取", st == 200 and len(body) == 1 and body[0]["content"] == "hi")
    req = urllib.request.Request(BASE + "/api/chat/history", method="DELETE")
    urllib.request.urlopen(req, timeout=20)

    # 10 对战搜索
    st, body = get_json("/api/battle/search/pokemon?q=" + urllib.parse.quote("皮卡"))
    check("对战宝可梦搜索", st == 200 and len(body.get("items", [])) >= 1
          and body["items"][0]["no"] == 25)

    # 11 伤害计算（与 Web.Tests 同一基线）
    st, body = post_json("/api/battle/damage", {"attackerNo": 4, "defenderNo": 25, "moveNo": 33})
    check("POST /api/battle/damage 基线 [19..23]",
          st == 200 and body.get("minDamage") == 19 and body.get("maxDamage") == 23,
          f"body={body}")

    # 12 速度线
    st, body = get_json("/api/battle/speed")
    check("GET /api/battle/speed 含皮卡丘", st == 200 and len(body) > 0
          and any(r.get("nameZh") == "皮卡丘" for r in body))

    # 13 打击面 roster
    st, body = get_json("/api/battle/roster")
    check("GET /api/battle/roster ≥9 项", st == 200 and len(body.get("items", [])) >= 9)

    # 14 资料目录（夹具无 moves/abilities 详情目录，应降级而不是 500）
    st, body = get_json("/api/reference/moves?pageSize=5")
    check("资料库招式列表可用", st == 200 and body.get("total") == 11 and body.get("available") is True,
          f"total={body.get('total')}")
    st, body = get_json("/api/reference/moves/85")
    check("招式详情缺失时降级", st == 200 and body.get("nameZh") == "十万伏特"
          and body.get("hasDetail") is False and body.get("note"))
    st, body = get_json("/api/reference/abilities")
    check("资料库特性列表可用", st == 200 and body.get("total") == 1)
    st, body = get_json("/api/reference/items")
    check("资料库道具列表可用", st == 200 and body.get("total") == 1
          and body["items"][0].get("nameZh") == "伤药")

    # 15 共享规则参数校验
    check("等级越界返回 400",
          post_status("/api/battle/damage", {"attackerNo": 4, "defenderNo": 25, "moveNo": 33, "level": 101}) == 400)
    check("SP 超预算返回 400",
          post_status("/api/battle/damage", {"attackerNo": 4, "defenderNo": 25, "moveNo": 33,
                                            "atkSp": {"atk": 32, "spa": 32, "spe": 32}}) == 400)

    # 16 打击面走共享引擎
    st, body = post_json("/api/battle/coverage",
                         {"attackerNo": 25, "moveNos": [85], "level": 50, "atkPreset": "none"})
    check("打击面返回目标与引擎版本", st == 200 and len(body.get("targets", [])) >= 8
          and body.get("engineVersion") == "3")


def main():
    attached = "--attached" in sys.argv
    proc = None
    tmp = None
    try:
        if attached:
            if not port_in_use():
                print("附加模式：5000 端口无后端在跑，请先启动。")
                return 2
        else:
            if port_in_use():
                print("5000 端口已被占用（可能有正在运行的 PokemonDex.Web），请先停止后重试。")
                return 2
            dotnet = find_dotnet()
            print(f"构建后端 ({dotnet}) ...")
            subprocess.run([dotnet, "build", WEB_DIR, "-c", "Debug", "--nologo", "-v", "q"],
                           check=True, capture_output=True)
            tmp = tempfile.mkdtemp(prefix="pokemondex-smoke-")
            create_fixture(os.path.join(tmp, "data"))
            env = os.environ.copy()
            env["POKEMON_DATA_DIR"] = os.path.join(tmp, "data")
            env["POKEMON_DB_PATH"] = os.path.join(tmp, "smoke.db")
            env["ASPNETCORE_ENVIRONMENT"] = "Production"
            print("启动后端（首次需导入夹具数据）...")
            # cwd 用临时目录：验证后端不依赖仓库工作目录（typechart 走程序目录兜底，
            # 也不会误读仓库 tools/cache 下的冠军过滤文件）
            proc = subprocess.Popen([dotnet, WEB_DLL], cwd=tmp, env=env,
                                    stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if not wait_backend():
                print("后端 180 秒内未就绪。")
                return 2

        print(f"后端就绪，开始冒烟（{BASE}）...")
        run_checks()
        print(f"\n结果: {PASS} 通过, {FAIL} 失败")
        return 1 if FAIL else 0
    finally:
        if proc is not None:
            if os.name == "nt":
                subprocess.run(["taskkill", "/PID", str(proc.pid), "/T", "/F"],
                               capture_output=True)
            else:
                proc.terminate()
        if tmp is not None:
            shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
