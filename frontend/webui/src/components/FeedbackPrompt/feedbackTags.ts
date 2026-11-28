// Тексти тегів відгуку: бекенд (GET /personalization/tags) віддає лише коди, переклад живе тут.
// Невідомий код (новий тег у довіднику) показується як є, щоб користувач міг його вибрати.
export const feedbackTagLabels: Record<string, string> = {
  colors_clash: 'Кольори не поєднуються',
  style_mismatch: 'Речі з різних стилів',
  proportions_off: 'Невдалі пропорції',
  wrong_weather: 'Не для такої погоди',
  wrong_occasion: 'Не для цього приводу',
  item_misrecognized: 'Річ розпізнана неправильно',
  too_boring: 'Нудно',
  repeated_items: 'Одні й ті самі речі',
  not_my_style: 'Не мій стиль',
  uncomfortable: 'Незручно',
  other: 'Інше',
};

export const feedbackTagLabel = (code: string) => feedbackTagLabels[code] ?? code;

export const ratingLabels = ['Жахливо', 'Погано', 'Нормально', 'Добре', 'Чудово'];
