// Назви кольорів, які повертає розпізнавання (ParseImageService, color_detector.py).
// Саме ці рядки зберігаються в речах, і за ними працює правило несумісних кольорів
// (OutfitNetworkService, appsettings.json), тому списки треба міняти разом.
export const ITEM_COLORS = ['Білий', 'Чорний', 'Сірий', 'Червоний', 'Синій', 'Зелений'] as const;

export const ITEM_COLOR_OPTIONS = ITEM_COLORS.map((color) => ({ value: color, label: color }));

export const DEFAULT_ITEM_COLOR: (typeof ITEM_COLORS)[number] = 'Чорний';
