import React, { useEffect, useState } from 'react';
import { Drawer } from 'antd';
import {
  AppstoreOutlined,
  CloseOutlined,
  LoginOutlined,
  LogoutOutlined,
  MenuOutlined,
  ShoppingCartOutlined,
  SkinOutlined,
  TeamOutlined,
  ThunderboltOutlined,
  UserOutlined,
} from '@ant-design/icons';
import { Link, NavLink, useLocation, useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { getUserRoles, hasPremiumAccess } from '@/hooks/jwtauth/getUserRoles';
import { authService } from '@/hooks/jwtauth/AuthService';
import { useUser } from '@/hooks/users/useUser';
import { PURCHASE_CHECK_ENABLED } from '@/utils/features';
import './Header.css';

interface NavItem {
  to: string;
  label: string;
  icon: React.ReactNode;
}

const Header: React.FC = () => {
  const location = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [menuOpen, setMenuOpen] = useState(false);
  // Лічильник лише змушує перечитати токени з localStorage після виходу (навіть якщо ми вже на /login)
  const [, setAuthVersion] = useState(0);

  // Авторизованість визначаємо так само, як ProtectedRoute: наявність будь-якого з токенів
  const isAuthorized = Boolean(authService.getToken() || authService.getRefreshToken());
  // Нікнейм у токені немає (лише nameid і ролі), тому беремо його з профілю: свій профіль бачить кожен
  const { data: currentUser } = useUser(isAuthorized ? authService.getUserId() ?? undefined : undefined);
  const nickname = currentUser?.login;

  const handleLogout = () => {
    authService.clearTokens();
    // Прибираємо кеш запитів, щоб наступний користувач не побачив дані попереднього
    queryClient.clear();
    setAuthVersion((v) => v + 1);
    setMenuOpen(false);
    navigate('/login');
  };

  // Ролі читаємо з токена напряму: AuthProvider ще не підключено. Сервіси перевіряють ролі самі, це лише видимість посилань
  const roles = getUserRoles();
  const isAdmin = roles.includes('Admin');
  // Сторінка дизайнера доступна ролям Designer і Admin (як DesignerPolicy на бекенді)
  const isDesigner = roles.includes('Designer') || isAdmin;
  const isPremium = PURCHASE_CHECK_ENABLED && hasPremiumAccess(roles);

  // Закриваємо мобільне меню після переходу на іншу сторінку
  useEffect(() => {
    setMenuOpen(false);
  }, [location.pathname]);

  const mainLinks: NavItem[] = [
    { to: '/shelfs', label: 'Гардероб', icon: <AppstoreOutlined /> },
    { to: '/outfits', label: 'Образи', icon: <ThunderboltOutlined /> },
    ...(isPremium ? [{ to: '/purchase-check', label: 'Чи купувати?', icon: <ShoppingCartOutlined /> }] : []),
    ...(isDesigner ? [{ to: '/designer', label: 'Дизайнер', icon: <SkinOutlined /> }] : []),
    ...(isAdmin ? [{ to: '/user-management', label: 'Користувачі', icon: <TeamOutlined /> }] : []),
  ];

  // Гість бачить лише Login; авторизований: Logout і праворуч нього іконка з нікнеймом, що відкриває налаштування профілю
  const accountLinks: NavItem[] = isAuthorized
    ? []
    : [{ to: '/login', label: 'Вхід', icon: <LoginOutlined /> }];

  const renderAccountExtras = () =>
    isAuthorized && (
      <>
        <button type="button" className="nav-link nav-link-button" onClick={handleLogout}>
          <span className="nav-link-icon">
            <LogoutOutlined />
          </span>
          <span className="nav-link-label">Вийти</span>
        </button>
        {/* Показуємо завжди, поки є токен: без нікнейма (ще вантажиться чи профіль недоступний) лишається "Профіль", щоб налаштування не зникли */}
        <NavLink
          to="/settings"
          className={({ isActive }) => `nav-user${isActive ? ' nav-user-active' : ''}`}
          title="Налаштування профілю"
          aria-label="Налаштування профілю"
        >
          <span className="nav-link-icon">
            <UserOutlined />
          </span>
          <span className="nav-user-name">{nickname ?? 'Профіль'}</span>
        </NavLink>
      </>
    );

  const renderLink = (item: NavItem) => (
    <NavLink
      key={item.to}
      to={item.to}
      className={({ isActive }) => `nav-link${isActive ? ' nav-link-active' : ''}`}
    >
      <span className="nav-link-icon">{item.icon}</span>
      <span className="nav-link-label">{item.label}</span>
    </NavLink>
  );

  return (
    <header className="header">
      <div className="header-inner">
        <Link to="/shelfs" className="brand" aria-label="OnlineShelf — гардероб">
          <span className="brand-mark">
            <SkinOutlined />
          </span>
          <span className="brand-name">OnlineShelf</span>
        </Link>

        {/* Десктопна навігація */}
        <nav className="nav nav-desktop" aria-label="Головна навігація">
          {mainLinks.map(renderLink)}
        </nav>
        <nav className="nav nav-desktop nav-account" aria-label="Навігація акаунта">
          {accountLinks.map(renderLink)}
          {renderAccountExtras()}
        </nav>

        {/* Кнопка мобільного меню */}
        <button
          type="button"
          className="menu-btn"
          onClick={() => setMenuOpen(true)}
          aria-label="Відкрити меню"
          aria-expanded={menuOpen}
        >
          <MenuOutlined />
        </button>
      </div>

      <Drawer
        open={menuOpen}
        onClose={() => setMenuOpen(false)}
        placement="right"
        width="min(86vw, 340px)"
        closable={false}
        rootClassName="mobile-menu"
        styles={{ body: { padding: 0 }, header: { display: 'none' } }}
      >
        <div className="drawer-head">
          <span className="brand-name">Меню</span>
          <button type="button" className="menu-btn" onClick={() => setMenuOpen(false)} aria-label="Закрити меню">
            <CloseOutlined />
          </button>
        </div>
        <nav className="nav nav-drawer" aria-label="Мобільна навігація">
          {mainLinks.map(renderLink)}
          <div className="drawer-divider" />
          {accountLinks.map(renderLink)}
          {renderAccountExtras()}
        </nav>
      </Drawer>
    </header>
  );
};

export default Header;
