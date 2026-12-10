"""Тестовий гардероб з фото: окремі речі, вирізані з датасету тренувального сендбокса ParseImageService.

    ml/.venv/Scripts/python.exe backend/Microservices/scripts/seed_sandbox_wardrobe.py --apply

Що робить:
  1. Бере розмітку YOLO з training_sandbox/data/labels/test і добирає по кілька речей кожного типу:
     достатньо великі рамки, на яких майже немає інших речей (кроп не змішується з сусіднім одягом).
  2. Вирізає кропи й кладе в <repo>/images (ту теку монтує ImageService): {guid}_big.webp, {guid}_small.webp, {guid}_orig.
  3. Атрибути (колір, сезон, візерунок, матеріал) бере у справжнього ParseImageService через
     GET /shelfs/image/recognize/{файл}, тобто так само, як при завантаженні фото користувачем.
     Якщо Parse визначив інший тип, ніж у розмітці, річ відкидається, а її файли видаляються.
  4. Пише seed.sql, cleanup.sql і manifest.json в ml/data/sanity/sandbox_seed, а з --apply виконує seed.sql
     у контейнері online-shelf-db.

Ембединги скрипт не рахує: їх дорахує backfill ShelfsService (старт сервісу або POST /shelfs/items/embeddings/backfill).
Скрипт ідемпотентний: Id речей детерміновані (uuid5 від фото й рамки), повторний запуск перезаписує ті самі файли й рядки.
Потрібні запущені контейнери shelfs-service, image-service, parse-image-service і БД.
"""

from __future__ import annotations

import argparse
import json
import random
import subprocess
import sys
import urllib.error
import urllib.request
import uuid
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image

REPO = Path(__file__).resolve().parents[3]
SANDBOX = REPO / "backend/Microservices/ParseImageService/training_sandbox/data"
NAMESPACE = uuid.UUID("5a4d2f3c-0b6e-4f1e-9a53-0d6c3e8f7a11")
SMALL_SIZE = (100, 100)  # як у ImageService

USER_ID = "d1437f42-8b54-4a02-b0a5-800426cd7580"  # admin (UserService)
MAIN_SHELF = ("11111111-1111-1111-1111-111111111111", "Main Shelf")
SECOND_SHELF = ("22222222-2222-2222-2222-222222222222", "Secondary Shelf")


@dataclass(frozen=True)
class TypeSpec:
    cls: int          # клас YOLO (data.yaml / ParseImageService/classes.json)
    parse_name: str   # назва типу, яку повертає Parse (значення довідника Type)
    ua: str           # назва для списку речей
    count: int        # скільки речей хочемо
    shelf: tuple[str, str]
    min_side: int     # мінімальна менша сторона рамки в пікселях
    clean_bg: bool = False     # вимагати світлий однорідний фон (продуктове фото): інакше кроп взуття/аксесуара — це ноги, обличчя, зап'ястя
    trust_label: bool = False  # Parse часто плутає цей тип на кропі (спідниця → сукня): тип беремо з розмітки датасету


SPECS = [
    TypeSpec(0, "shirt", "Сорочка", 2, MAIN_SHELF, 200),
    TypeSpec(1, "top, t-shirt, sweatshirt", "Футболка", 3, MAIN_SHELF, 200),
    TypeSpec(2, "sweater", "Светр", 2, MAIN_SHELF, 200),
    TypeSpec(3, "cardigan", "Кардиган", 1, MAIN_SHELF, 200),
    TypeSpec(5, "vest", "Жилет", 1, MAIN_SHELF, 150, trust_label=True),
    TypeSpec(6, "pants", "Штани", 3, MAIN_SHELF, 200),
    TypeSpec(7, "shorts", "Шорти", 2, MAIN_SHELF, 150, trust_label=True),
    TypeSpec(8, "skirt", "Спідниця", 2, MAIN_SHELF, 150, trust_label=True),
    TypeSpec(10, "dress", "Сукня", 3, MAIN_SHELF, 200),
    TypeSpec(11, "jumpsuit", "Комбінезон", 1, MAIN_SHELF, 200, trust_label=True),
    TypeSpec(4, "jacket", "Куртка", 3, SECOND_SHELF, 200),
    TypeSpec(9, "coat", "Пальто", 2, SECOND_SHELF, 200),
    TypeSpec(22, "shoe", "Взуття", 4, SECOND_SHELF, 100, clean_bg=True, trust_label=True),
]

MARGIN = 0.05
MAX_OVERLAP = 0.25      # частка площі рамки, зайнята рамками інших класів
MAX_ASPECT = 4.0
CANDIDATES_PER_ITEM = 15 # скільки кандидатів перевіряти на одну потрібну річ, якщо Parse відсіює частину


@dataclass
class Box:
    cls: int
    x1: float
    y1: float
    x2: float
    y2: float

    @property
    def area(self) -> float:
        return max(0.0, self.x2 - self.x1) * max(0.0, self.y2 - self.y1)


@dataclass
class Candidate:
    split: str
    image_id: str
    box: tuple[int, int, int, int]  # x1, y1, x2, y2 у пікселях
    score: float


def read_labels(path: Path, width: int, height: int) -> list[Box]:
    boxes = []
    for line in path.read_text().splitlines():
        parts = line.split()
        if len(parts) != 5:
            continue
        cls, cx, cy, w, h = int(parts[0]), *map(float, parts[1:])
        boxes.append(Box(cls, (cx - w / 2) * width, (cy - h / 2) * height, (cx + w / 2) * width, (cy + h / 2) * height))
    return boxes


def overlap_fraction(box: Box, others: list[Box]) -> float:
    """Яку частку площі рамки перекривають рамки інших класів (грубо, сумою: достатньо для відсіву)."""
    covered = 0.0
    for o in others:
        iw = min(box.x2, o.x2) - max(box.x1, o.x1)
        ih = min(box.y2, o.y2) - max(box.y1, o.y1)
        if iw > 0 and ih > 0:
            covered += iw * ih
    return covered / box.area if box.area else 1.0


def load_index(split: str) -> list[tuple[str, str, int, int, list[Box]]]:
    """Усі фото спліту з розміткою: (спліт, id, ширина, висота, рамки). Розмір береться з заголовка JPEG без декодування."""
    index = []
    for label_file in sorted((SANDBOX / "labels" / split).glob("*.txt")):
        image_path = SANDBOX / "images" / split / f"{label_file.stem}.jpg"
        if not image_path.exists():
            continue
        with Image.open(image_path) as im:
            width, height = im.size
        index.append((split, label_file.stem, width, height, read_labels(label_file, width, height)))
    return index


def is_clean_background(crop: Image.Image, threshold: float = 0.6) -> bool:
    """Продуктове фото: по краях кропа переважно майже білий фон."""
    pixels = np.asarray(crop.convert("RGB").resize((64, 64)))
    ring = np.concatenate([pixels[:4].reshape(-1, 3), pixels[-4:].reshape(-1, 3),
                           pixels[:, :4].reshape(-1, 3), pixels[:, -4:].reshape(-1, 3)])
    return float((ring.min(axis=1) > 225).mean()) >= threshold


def find_candidates(index, spec: TypeSpec, rng: random.Random) -> list[Candidate]:
    candidates: list[Candidate] = []
    for split, image_id, width, height, boxes in index:
        same = [b for b in boxes if b.cls == spec.cls]
        if not same:
            continue

        if spec.cls == 22:
            # взуття: кожен черевик окремо (тісніший кроп, менше ніг); у кадрі їх рідко більше чотирьох
            if len(same) > 4:
                continue
            targets = same
        else:
            # кілька екземплярів одного класу в кадрі (два верхи) дають неоднозначний кроп
            if len(same) != 1:
                continue
            targets = same

        others = [b for b in boxes if b.cls != spec.cls]
        for target in targets:
            w, h = target.x2 - target.x1, target.y2 - target.y1
            if min(w, h) < spec.min_side or max(w, h) / max(1.0, min(w, h)) > MAX_ASPECT:
                continue
            if overlap_fraction(target, others) > MAX_OVERLAP:
                continue
            # більша річ → якісніший кроп; випадкова добавка розводить вибір між запусками з різним seed
            candidates.append(Candidate(split, image_id, (int(target.x1), int(target.y1), int(target.x2), int(target.y2)),
                                        target.area / (width * height) + rng.random() * 0.02))
    candidates.sort(key=lambda c: c.score, reverse=True)
    return candidates


def make_crop(candidate: Candidate) -> Image.Image:
    image = Image.open(SANDBOX / "images" / candidate.split / f"{candidate.image_id}.jpg").convert("RGB")
    x1, y1, x2, y2 = candidate.box
    mx, my = int((x2 - x1) * MARGIN), int((y2 - y1) * MARGIN)
    return image.crop((max(0, x1 - mx), max(0, y1 - my), min(image.width, x2 + mx), min(image.height, y2 + my)))


def write_images(image_dir: Path, guid: str, crop: Image.Image) -> tuple[str, str]:
    big, small = f"{guid}_big.webp", f"{guid}_small.webp"
    crop.save(image_dir / big, "WEBP")
    thumb = crop.copy()
    thumb.thumbnail(SMALL_SIZE)
    thumb.save(image_dir / small, "WEBP")
    crop.save(image_dir / f"{guid}_orig", "JPEG", quality=95)
    return big, small


def remove_images(image_dir: Path, guid: str) -> None:
    for name in (f"{guid}_big.webp", f"{guid}_small.webp", f"{guid}_orig"):
        (image_dir / name).unlink(missing_ok=True)


def recognize(api: str, big_name: str, cache: dict) -> dict | None:
    """Атрибути від ParseImageService через ShelfsService. None — Parse не впорався. Відповіді кешуються між запусками."""
    if big_name in cache:
        return cache[big_name]
    try:
        with urllib.request.urlopen(f"{api}/shelfs/image/recognize/{big_name}", timeout=180) as response:
            payload = json.load(response)
    except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
        print(f"    recognize failed: {error}")
        return None
    if not payload.get("success"):
        print(f"    parse said: {payload.get('errorMessage')}")
        cache[big_name] = None
        return None
    cache[big_name] = payload["attributes"]
    return payload["attributes"]


def dictionary(api: str, type_name: str) -> dict[str, int]:
    """Значення → ключ довідника атрибута (як у БД), щоб звіряти тип від Parse з розміткою й ставити сезон."""
    with urllib.request.urlopen(f"{api}/shelfs/items/attributes", timeout=30) as response:
        payload = json.load(response)
    dto = next(t for t in payload["attributesValues"] if t["typeName"] == type_name)
    return {o["value"]: o["key"] for o in dto["options"]}


def season_by_type(parse_name: str, seasons: dict[str, int]) -> int:
    """Те саме правило, що в ParseImageService/app/core/season_rules.py: сезонні лише явні типи, решта 0 (всесезонна)."""
    if parse_name in {"shorts", "skirt"}:
        return seasons["Midle summer"]
    if parse_name in {"coat", "sweater", "cardigan", "glove", "scarf", "cape"}:
        return seasons["Midle winter"]
    return 0


def center_color(crop: Image.Image) -> str:
    """Запасний колір, коли Parse не розібрав кроп: медіана центральної частини."""
    w, h = crop.size
    center = np.asarray(crop.crop((int(w * .3), int(h * .3), int(w * .7), int(h * .7))).convert("RGB")).reshape(-1, 3)
    r, g, b = np.median(center, axis=0)
    return f"#{int(r):02X}{int(g):02X}{int(b):02X}"


def sql_text(value: str) -> str:
    return "'" + value.replace("'", "''") + "'"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--api", default="http://localhost:8081", help="адреса ShelfsService (REST)")
    parser.add_argument("--image-dir", type=Path, default=REPO / "images", help="тека ImageService")
    parser.add_argument("--out-dir", type=Path, default=REPO / "ml/data/sanity/sandbox_seed")
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--apply", action="store_true", help="виконати seed.sql у контейнері online-shelf-db")
    args = parser.parse_args()

    sys.stdout.reconfigure(encoding="utf-8")  # консоль Windows (cp1251) не вміє «→» та частину літер
    rng = random.Random(args.seed)
    args.image_dir.mkdir(parents=True, exist_ok=True)
    args.out_dir.mkdir(parents=True, exist_ok=True)

    keys = dictionary(args.api, "Type")
    seasons = dictionary(args.api, "Season")
    cache_file = args.out_dir / "recognize_cache.json"
    cache: dict = json.loads(cache_file.read_text(encoding="utf-8")) if cache_file.exists() else {}
    index = {"test": load_index("test")}
    print(f"{len(index['test'])} labelled photos in sandbox test split")
    previous = ({e["big_image"] for e in json.loads((args.out_dir / "manifest.json").read_text(encoding="utf-8"))}
                if (args.out_dir / "manifest.json").exists() else set())

    rows, manifest, shelves = [], [], {}
    for spec in SPECS:
        if spec.clean_bg and "train" not in index:
            # у тестовому спліті мало чистих фото взуття й аксесуарів, тому для них додаємо train
            index["train"] = load_index("train")
            print(f"{len(index['train'])} labelled photos in sandbox train split")
        found = find_candidates([x for split in (["test", "train"] if spec.clean_bg else ["test"]) for x in index[split]], spec, rng)
        print(f"{spec.parse_name}: {len(found)} candidates, need {spec.count}")
        kept = tried = 0
        for candidate in found:
            if kept >= spec.count or tried >= spec.count * CANDIDATES_PER_ITEM:
                break
            crop = make_crop(candidate)
            if spec.clean_bg and not is_clean_background(crop):
                continue
            tried += 1
            guid = str(uuid.uuid5(NAMESPACE, f"{candidate.split}:{candidate.image_id}:{spec.cls}:{candidate.box}"))
            big, small = write_images(args.image_dir, guid, crop)
            attributes = recognize(args.api, big, cache)
            parse_agrees = attributes is not None and attributes.get("attributeType") == keys[spec.parse_name]
            if not parse_agrees and not spec.trust_label:
                if attributes is not None:
                    print(f"    type mismatch: parse={attributes.get('attributeType')}, label={keys[spec.parse_name]}; skipped")
                remove_images(args.image_dir, guid)
                continue
            # trust_label: тип і сезон з розмітки, решту (колір, візерунок, матеріал) беремо від Parse, а за його відсутності — запасні значення
            attributes = attributes or {}
            kept += 1
            name = f"{spec.ua} {kept}"
            favorite = (len(rows) % 5 == 0)
            shelves[spec.shelf[0]] = spec.shelf[1]
            rows.append({
                "id": str(uuid.uuid5(NAMESPACE, f"item:{guid}")), "name": name, "shelf": spec.shelf[0],
                "big": big, "small": small,
                "main": attributes.get("attributeColorMain") or center_color(crop),
                "second": attributes.get("attributeColorSecond") or center_color(crop),
                "type": keys[spec.parse_name],
                "season": attributes.get("attributeSeason", 0) if parse_agrees else season_by_type(spec.parse_name, seasons),
                "pattern": attributes.get("attributePattern") or 1,
                "material": attributes.get("attributeMaterial", 0),
                "favorite": favorite,
            })
            manifest.append({"name": name, "label_class": spec.parse_name, "type_source": "parse" if parse_agrees else "label",
                             "source_image": f"{candidate.split}/{candidate.image_id}.jpg", "box": candidate.box, "big_image": big,
                             "attributes": attributes})
            r = rows[-1]
            print(f"  + {name} [{'parse' if parse_agrees else 'label'}]: type={r['type']} season={r['season']} "
                  f"pattern={r['pattern']} material={r['material']} color={r['main']}")
        if kept < spec.count:
            print(f"  ! only {kept}/{spec.count} for {spec.parse_name}")

    if not rows:
        print("nothing to seed", file=sys.stderr)
        return 1

    values = ",\n".join(
        f"({sql_text(r['id'])}::uuid, {sql_text(r['name'])}, {sql_text(USER_ID)}::uuid, {sql_text(r['shelf'])}::uuid, "
        f"{sql_text(r['big'])}, {sql_text(r['small'])}, now(), now(), '', {sql_text(r['main'])}, {sql_text(r['second'])}, "
        f"{r['material']}, {r['pattern']}, {r['season']}, {r['type']}, {str(r['favorite']).lower()})"
        for r in rows)
    shelf_rows = ",\n".join(
        f"({sql_text(sid)}::uuid, {sql_text(name)}, now(), now(), {sql_text(USER_ID)}::uuid, '')"
        for sid, name in shelves.items())
    seed = f"""BEGIN;
INSERT INTO shelf_service."Shelfs" ("Id", "Name", "DateCreated", "UpdatedAt", "UserId", "positionKey") VALUES
{shelf_rows}
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO shelf_service."Items" ("Id", "Name", "UserId", "ShelfId", "BigImage", "SmallImage", "DateCreated", "UpdatedAt",
    "positionKey", "AttributeColorMain", "AttributeColorSecond", "AttributeMatterial", "AttributePattern", "AttributeSeason",
    "AttributeType", "isFavorite") VALUES
{values}
ON CONFLICT ("Id") DO UPDATE SET
    "Name" = EXCLUDED."Name", "ShelfId" = EXCLUDED."ShelfId", "BigImage" = EXCLUDED."BigImage", "SmallImage" = EXCLUDED."SmallImage",
    "AttributeColorMain" = EXCLUDED."AttributeColorMain", "AttributeColorSecond" = EXCLUDED."AttributeColorSecond",
    "AttributeMatterial" = EXCLUDED."AttributeMatterial", "AttributePattern" = EXCLUDED."AttributePattern",
    "AttributeSeason" = EXCLUDED."AttributeSeason", "AttributeType" = EXCLUDED."AttributeType",
    "isFavorite" = EXCLUDED."isFavorite", "UpdatedAt" = now();
COMMIT;
"""
    ids = ", ".join(sql_text(r["id"]) + "::uuid" for r in rows)
    cleanup = f"""BEGIN;
DELETE FROM shelf_service."Items" WHERE "Id" IN ({ids});
COMMIT;
-- Файли речей: {", ".join(r["big"] for r in rows[:2])}, ... (див. manifest.json; видалити з теки images вручну або через DELETE /shelfs/items/{{id}})
"""
    cache_file.write_text(json.dumps(cache, ensure_ascii=False), encoding="utf-8")
    # файли речей з попереднього запуску, які цього разу не потрапили в набір, зайві
    for stale in previous - {r["big"] for r in rows}:
        remove_images(args.image_dir, stale.removesuffix("_big.webp"))
    (args.out_dir / "seed.sql").write_text(seed, encoding="utf-8")
    (args.out_dir / "cleanup.sql").write_text(cleanup, encoding="utf-8")
    (args.out_dir / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"\n{len(rows)} items → {args.out_dir}")

    if args.apply:
        result = subprocess.run(
            ["docker", "exec", "-i", "online-shelf-db", "psql", "-U", "admin", "-d", "onlineShelf_db", "-v", "ON_ERROR_STOP=1"],
            input=seed.encode("utf-8"), capture_output=True)
        print(result.stdout.decode(errors="replace") + result.stderr.decode(errors="replace"))
        if result.returncode != 0:
            return result.returncode
    return 0


if __name__ == "__main__":
    sys.exit(main())
