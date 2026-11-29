import { isAxiosError } from "axios";

// Axios віддає англійські тексти («Request failed with status code 404», «Network Error»),
// тож для сповіщень показуємо український опис за кодом відповіді.
export const getErrorMessage = (error: unknown): string => {
  if (!isAxiosError(error)) return "Сталася помилка. Спробуйте ще раз.";
  if (!error.response) return "Немає з'єднання з сервером.";

  switch (error.response.status) {
    case 400: return "Некоректний запит.";
    case 401: return "Потрібно увійти в систему.";
    case 403: return "Недостатньо прав для цієї дії.";
    case 404: return "Не знайдено.";
    case 409: return "Конфлікт: дію не можна виконати в поточному стані.";
    default: return error.response.status >= 500
      ? "Помилка на сервері. Спробуйте пізніше."
      : `Не вдалося виконати запит (код ${error.response.status}).`;
  }
};
