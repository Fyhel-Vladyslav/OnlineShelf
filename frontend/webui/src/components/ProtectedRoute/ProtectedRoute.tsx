import React from 'react';
import { Navigate, useLocation, Outlet } from 'react-router-dom';
import { authService } from "@/hooks/jwtauth/AuthService";
import { getUserRoles } from "@/hooks/jwtauth/getUserRoles";

interface ProtectedRouteProps {
  /** Якщо задано, потрібна хоча б одна з цих ролей; інакше достатньо бути залогіненим. */
  roles?: string[];
}

export const ProtectedRoute: React.FC<ProtectedRouteProps> = ({ roles }) => {
  const location = useLocation();
  const hasAccessToken = authService.getToken();
  const hasRefreshToken = authService.getRefreshToken();

  // API тепер вимагає токен для всього, окрім входу й реєстрації: без токенів ведемо на логін
  if (!hasAccessToken && !hasRefreshToken) {
    const currentPath = location.pathname + location.search;
    return <Navigate to={`/login?redirectTo=${encodeURIComponent(currentPath)}`} replace />;
  }

  // Роль лише ховає сторінку; справжню перевірку виконують сервіси за токеном
  if (roles && !getUserRoles().some((role) => roles.includes(role))) {
    return <Navigate to="/shelfs" replace />;
  }

  // Outlet автоматично відрендерить той вкладений Route, на який намагається зайти користувач
  return <Outlet />;
};
