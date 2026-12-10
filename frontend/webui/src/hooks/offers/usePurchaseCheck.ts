import { useMutation } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import {
  purchaseCheckApi,
  type PurchaseCheckRequest,
  type PurchaseCheckResponse,
} from "@/api/offers/purchaseCheckApi";

/** Зрозумілий текст помилки запиту: 403 (немає преміуму), 429 (ліміт), 400 (файл), 503 (Parse/Shelfs). */
export const getPurchaseCheckErrorMessage = (error: unknown): string => {
  if (!isAxiosError(error)) return "Не вдалося виконати перевірку.";
  const status = error.response?.status;
  const data = error.response?.data as
    | { errors?: Record<string, string[]>; detail?: string; message?: string }
    | string
    | undefined;

  if (status === 403) return "Перевірка покупки доступна для преміум-акаунта.";
  if (status === 429) return "Забагато перевірок, спробуйте за хвилину.";
  if (status === 503) return "Сервіс розпізнавання тимчасово недоступний, спробуйте пізніше.";
  if (status === 413) return "Файл завеликий.";
  if (typeof data === "string" && data) return data;
  if (status === 400 && data && typeof data === "object" && data.errors) {
    const first = Object.values(data.errors).flat()[0];
    if (first) return first;
  }
  if (!error.response) return "Немає з'єднання з сервером.";
  return `Не вдалося виконати перевірку (код ${status}).`;
};

/** Один запит перевірки покупки; повторний запит з виправленим типом іде з тим самим файлом. */
export const usePurchaseCheck = () =>
  useMutation<PurchaseCheckResponse, Error, PurchaseCheckRequest>({
    mutationFn: async (request) => (await purchaseCheckApi.check(request)).data,
  });
