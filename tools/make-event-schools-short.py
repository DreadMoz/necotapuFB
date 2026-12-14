# モニタ用の小さい表（code → short）を、Assets/Resources/EventSchools.json から WebGL/event-schools.json に作る。
# 使い方（リポジトリルートで）：python3 tools/make-event-schools-short.py
# CSV からは make-event-schools.py の 4 つ目の引数でも作れる。
import json

SRC = "Assets/Resources/EventSchools.json"
OUT = "WebGL/event-schools.json"

data = json.load(open(SRC, encoding="utf-8"))
short_map = {s["code"]: s["short"] for s in data["schools"] if s["code"] != "OTHER" and s.get("short")}
json.dump(short_map, open(OUT, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
print(len(short_map), "校 →", OUT)
