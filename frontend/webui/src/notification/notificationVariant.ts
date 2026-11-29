import { notificationColours } from "./notificationColours";
import type { NotificationItem } from "./notificationStore";

export type NotificationVariant = "success" | "warning" | "error" | "info";

/**
 * Вид сповіщення визначає значок. Спершу дивимось на HTTP-код, якщо він є:
 * 2xx → галочка, 4xx → знак оклику, 5xx → хрестик. Без коду (або з нечисловим)
 * вирішує колір, який передав виклик: зелений, помаранчевий, червоний, решта → інформація.
 */
export const getNotificationVariant = ({ code, colour }: Pick<NotificationItem, "code" | "colour">): NotificationVariant => {
  const status = Number(code);
  if (code !== undefined && Number.isInteger(status)) {
    if (status >= 200 && status < 300) return "success";
    if (status >= 400 && status < 500) return "warning";
    if (status >= 500) return "error";
  }

  switch (colour) {
    case notificationColours.Green: return "success";
    case notificationColours.Orange: return "warning";
    case notificationColours.Red: return "error";
    default: return "info";
  }
};
