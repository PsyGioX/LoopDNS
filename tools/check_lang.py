# © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
# Проверяет переводы: одинаковые ключи и подстановки, все ключи из кода существуют.
# Запуск из любой папки: python tools/check_lang.py
import json, pathlib, re, sys

app = pathlib.Path(__file__).resolve().parent.parent / "app"
base_name = "en-US.json"
errors = []

def pairs(items):
    keys = [k for k, _ in items]
    errors.extend(f"повтор ключа {k}" for k in {k for k in keys if keys.count(k) > 1})
    return dict(items)

def marks(text):
    return sorted(re.findall(r"\{\d+(?::[^{}]*)?\}", text))

langs = {p.name: json.loads(p.read_text(encoding="utf-8"), object_pairs_hook=pairs)
         for p in sorted((app / "lang").glob("*.json"))}
base = langs[base_name]

for name, words in langs.items():
    errors += [f"{name}: нет ключа {k}" for k in base.keys() - words.keys()]
    errors += [f"{name}: лишний ключ {k}" for k in words.keys() - base.keys()]
    for k in base.keys() & words.keys():
        if not words[k].strip():
            errors.append(f"{name}: пустая строка {k}")
        if marks(words[k]) != marks(base[k]):
            errors.append(f"{name}: в {k} не те подстановки, нужно {marks(base[k])}")
        if re.search(r"[{}]", re.sub(r"\{\d+(?::[^{}]*)?\}", "", words[k])):
            errors.append(f"{name}: в {k} лишняя фигурная скобка")
    if words.get("Csv.Header", "").count(";") != base["Csv.Header"].count(";"):
        errors.append(f"{name}: в Csv.Header другое число столбцов")

# ключи, записанные в коде строкой: T("...") и выбор внутри T(...)
prefixes = {k.split(".")[0] for k in base if "." in k}
for path in app.glob("*.cs"):
    for key in re.findall(r'"([A-Z][A-Za-z]+(?:\.[A-Za-z0-9]+)+)"', path.read_text(encoding="utf-8")):
        if key.split(".")[0] in prefixes and key not in base:
            errors.append(f"{path.name}: ключа {key} нет в {base_name}")

print("\n".join(sorted(errors)) or f"OK: языков {len(langs)}, строк {len(base)}")
sys.exit(1 if errors else 0)
