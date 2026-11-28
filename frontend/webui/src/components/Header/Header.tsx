import React, { useEffect, useState } from 'react';
import { Drawer } from 'antd';
import {
  AppstoreOutlined,
  CloseOutlined,
  LoginOutlined,
  MenuOutlined,
  SettingOutlined,
  SkinOutlined,
  TeamOutlined,
  ThunderboltOutlined,
} from '@ant-design/icons';
import { Link, NavLink, useLocation } from 'react-router-dom';
import { getUserRoles } from '@/hooks/jwtauth/getUserRoles';
import './Header.css';

interface NavItem {
  to: string;
  label: string;
  icon: React.ReactNode;
}

const Header: React.FC = () => {
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);

  // Ролі читаємо з токена напряму: AuthProvider ще не підключено. Сервіси перевіряють ролі самі, це лише видимість посилань
  const roles = getUserRoles();
  const isAdmin = roles.includes('Admin');
  // Сторінка дизайнера доступна ролям Designer і Admin (як DesignerPolicy на бекенді)
  const isDesigner = roles.includes('Designer') || isAdmin;

  // Закриваємо мобільне меню після переходу на іншу сторінку
  useEffect(() => {
    setMenuOpen(false);
  }, [location.pathname]);

  const mainLinks: NavItem[] = [
    { to: '/shelfs', label: 'Wardrobe', icon: <AppstoreOutlined /> },
    { to: '/outfits', label: 'Outfits', icon: <ThunderboltOutlined /> },
    ...(isDesigner ? [{ to: '/designer', label: 'Designer', icon: <SkinOutlined /> }] : []),
    ...(isAdmin ? [{ to: '/user-management', label: 'Users', icon: <TeamOutlined /> }] : []),
  ];

  const accountLinks: NavItem[] = [
    { to: '/settings', label: 'Settings', icon: <SettingOutlined /> },
    { to: '/login', label: 'Login', icon: <LoginOutlined /> },
  ];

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
        <Link to="/shelfs" className="brand" aria-label="OnlineShelf — wardrobe">
          <span className="brand-mark">
            <SkinOutlined />
          </span>
          <span className="brand-name">OnlineShelf</span>
        </Link>

        {/* Десктопна навігація */}
        <nav className="nav nav-desktop" aria-label="Main navigation">
          {mainLinks.map(renderLink)}
        </nav>
        <nav className="nav nav-desktop nav-account" aria-label="Account navigation">
          {accountLinks.map(renderLink)}
        </nav>

        {/* Кнопка мобільного меню */}
        <button
          type="button"
          className="menu-btn"
          onClick={() => setMenuOpen(true)}
          aria-label="Open menu"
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
          <span className="brand-name">Menu</span>
          <button type="button" className="menu-btn" onClick={() => setMenuOpen(false)} aria-label="Close menu">
            <CloseOutlined />
          </button>
        </div>
        <nav className="nav nav-drawer" aria-label="Mobile navigation">
          {mainLinks.map(renderLink)}
          <div className="drawer-divider" />
          {accountLinks.map(renderLink)}
        </nav>
      </Drawer>
    </header>
  );
};

export default Header;
