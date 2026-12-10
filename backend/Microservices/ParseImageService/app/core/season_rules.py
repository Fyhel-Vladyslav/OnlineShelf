"""Сезон речі за її типом.

Довідник Season у ShelfsService має 12 фаз (1..3 зима, 4..6 весна, 7..9 літо, 10..12 осінь), а OutfitOfferService
відсіює речі, чия фаза далі за SeasonTolerance від поточної. Клас «літо чи зима» не виражає, тому лише явно
сезонні типи отримують середину літа чи зими, а решта лишається 0, тобто «всесезонна».

Типи названо як у довіднику Type (класи Fashionpedia), а не як у старому датасеті.
"""

SUMMER_TYPES = {"shorts", "skirt"}
WINTER_TYPES = {"coat", "sweater", "cardigan", "glove", "scarf", "cape"}

# У довіднику БД написано «Midle» (помилка в сідері), тож шукаємо обидва написання
SUMMER_VALUES = ("midle summer", "middle summer")
WINTER_VALUES = ("midle winter", "middle winter")


def season_values_for_type(type_name: str) -> tuple[str, ...]:
    """Назви значень Season у довіднику для типу або порожній кортеж, якщо річ всесезонна."""
    name = (type_name or "").lower().strip()
    if name in SUMMER_TYPES:
        return SUMMER_VALUES
    if name in WINTER_TYPES:
        return WINTER_VALUES
    return ()
