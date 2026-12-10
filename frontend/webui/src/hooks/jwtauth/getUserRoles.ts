import { jwtDecode} from "jwt-decode";

// UserService кладе роль у claim ClaimTypes.Role (довге ім'я), а не в "roles": читаємо обидва варіанти.
// Одна роль приходить рядком, кілька масивом.
const ROLE_CLAIMS = [
  "roles",
  "role",
  "http://schemas.microsoft.com/ws/2008/06/identity/claims/role",
] as const;

type JwtPayload = Partial<Record<(typeof ROLE_CLAIMS)[number], string | string[]>>;

export function getUserRoles(): string[] {
  const token = localStorage.getItem("access_token");
  if (!token) return [];

  try {
    const decoded = jwtDecode<JwtPayload>(token);
    const roles = ROLE_CLAIMS.flatMap((claim) => {
      const value = decoded[claim];
      if (value === undefined) return [];
      return Array.isArray(value) ? value : [value];
    });
    return [...new Set(roles)];
  } catch {
    return [];
  }
}

/** Ролі з доступом до перевірки покупки (як PremiumPolicy на бекенді). */
export const PREMIUM_ACCESS_ROLES: string[] = ["PremiumUser", "Admin"];

export const hasPremiumAccess = (roles: string[]): boolean => roles.some((role) => PREMIUM_ACCESS_ROLES.includes(role));
