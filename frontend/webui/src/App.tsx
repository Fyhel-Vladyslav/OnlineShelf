import { BrowserRouter as Router, Routes, Route, Navigate } from 'react-router-dom';
import { ConfigProvider } from 'antd';
import ukUA from 'antd/locale/uk_UA';
import { StrictMode } from 'react';
import Layout from './components/Layout/Layout';
import LoginPage from './pages/auth/LoginPage';
import RegisterPage from './pages/auth/RegisterPage';
import BlockedPage from './pages/auth/BlockedPage';
import VerifyEmailPage from './pages/auth/VerifyEmailPage';
import ConfirmEmailPage from './pages/auth/ConfirmEmailPage';
import SettingsPage from './pages/settings/SettingsPage';
import UserManagementPage from './pages/userManagement/UserManagementPage';
import UserEditPage from './pages/userManagement/UserEditPage';
import ItemEditPage from './pages/item/ItemEditPage';
import CreateItemPage from './pages/item/CreateItemPage';
import './App.css';
import { NotificationRoot } from './notification/NotificationRoot';
import ShelfsPage from './pages/shelfs/ShelfsPage';
import { ProtectedRoute } from './components/ProtectedRoute/ProtectedRoute';
import { PREMIUM_ACCESS_ROLES } from './hooks/jwtauth/getUserRoles';
import OutfitOfferPage from './pages/outfits/OutfitOfferPage';
import DesignerPage from './pages/designer/DesignerPage';
import PurchaseCheckPage from './pages/purchase/PurchaseCheckPage';

// Єдина тема antd для всього застосунку (вкладені ConfigProvider на сторінках її доповнюють)
const appTheme = {
  token: {
    colorPrimary: '#7c8cff',
    borderRadius: 10,
    fontFamily: "'Inter', system-ui, -apple-system, 'Segoe UI', Roboto, Arial, sans-serif",
  },
  components: {
    // Звичайні кнопки на темному фоні сайту: темна поверхня замість білої
    Button: {
      defaultBg: '#262a32',
      defaultColor: 'rgba(255, 255, 255, 0.9)',
      defaultBorderColor: 'rgba(255, 255, 255, 0.18)',
      defaultHoverBg: '#30353f',
      defaultHoverColor: '#ffffff',
      defaultHoverBorderColor: '#7c8cff',
      defaultActiveBg: '#30353f',
      textTextColor: 'rgba(255, 255, 255, 0.7)',
      textTextHoverColor: '#ffffff',
      textHoverBg: 'rgba(255, 255, 255, 0.08)',
    },
  },
};

function App() {
  return (
    <StrictMode>
      <ConfigProvider theme={appTheme} locale={ukUA}>
      <NotificationRoot />
      <Router>
        <Layout>
          <Routes>
            <Route path="/" element={<Navigate to="/shelfs" replace />} />
            <Route path="/login" element={<LoginPage />} />
            <Route path="/register" element={<RegisterPage />} />
            <Route path="/blocked" element={<BlockedPage />} />
            <Route path="/verify-email" element={<VerifyEmailPage />} />
            <Route path="/confirm-email" element={<ConfirmEmailPage />} />
        
            <Route element={<ProtectedRoute />}>
              <Route path="/settings" element={<SettingsPage />} />
            </Route>
            <Route element={<ProtectedRoute roles={['Admin']} />}> 
              <Route path="/user-management" element={<UserManagementPage />} />
            </Route>
            <Route element={<ProtectedRoute roles={['Admin']} />}> 
              <Route path="/user-management/edit/:id" element={<UserEditPage />} />
            </Route>
            <Route element={<ProtectedRoute />}> 
              <Route path="/create-item" element={<CreateItemPage />} />
            </Route>
            <Route element={<ProtectedRoute />}> 
              <Route path="/item-edit/:id" element={<ItemEditPage />} />
            </Route>
            <Route element={<ProtectedRoute />}> 
              <Route path="/shelfs" element={<ShelfsPage />} />
            </Route>
            <Route element={<ProtectedRoute />}> 
              <Route path="/outfits" element={<OutfitOfferPage />} />
            </Route>
            <Route element={<ProtectedRoute roles={PREMIUM_ACCESS_ROLES} />}>
              <Route path="/purchase-check" element={<PurchaseCheckPage />} />
            </Route>
            <Route element={<ProtectedRoute roles={['Designer', 'Admin']} />}>
              <Route path="/designer" element={<DesignerPage />} />
            </Route>
          </Routes>
        </Layout>
      </Router>
      </ConfigProvider>
    </StrictMode>
  );
}

export default App;
