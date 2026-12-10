/**
 * Стан облікового запису (колонка Users.State). Числа збігаються з enum UserState у UserService
 * (UserService.Common/UserState.cs) і збережені в БД, тож порядок міняти не можна.
 */
export const UserState = {
  /** Щойно зареєстрований, пошту не підтверджено: доступні лише вхід, підтвердження, повторний лист і вихід (інше дає 403 email_not_confirmed). */
  New: 0,
  Active: 1,
  /** Жодних дій: вхід, оновлення токена й будь-які запити відхиляються з 403 user_blocked. */
  Blocked: 2,
} as const;

export type UserStateValue = (typeof UserState)[keyof typeof UserState];

/** Назви для інтерфейсу: на селекторі показуємо текст, а не число. */
export const userStateLabels: Record<UserStateValue, string> = {
  [UserState.New]: 'Новий (пошту не активовано)',
  [UserState.Active]: 'Активний',
  [UserState.Blocked]: 'Заблокований',
};

/** Варіанти для antd Select. */
export const userStateOptions: { value: UserStateValue; label: string }[] = (
  Object.values(UserState) as UserStateValue[]
).map((value) => ({ value, label: userStateLabels[value] }));

export const getUserStateLabel = (state: number): string =>
  userStateLabels[state as UserStateValue] ?? `Невідомий стан (${state})`;

/** Значення поля code у відповіді 403 для заблокованого користувача (UserService і Gateway). */
export const USER_BLOCKED_CODE = 'user_blocked';

/** Значення code у відповіді 403 для користувача, який не підтвердив пошту (стан New). */
export const EMAIL_NOT_CONFIRMED_CODE = 'email_not_confirmed';
