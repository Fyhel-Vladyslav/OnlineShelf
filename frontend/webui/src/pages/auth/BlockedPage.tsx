import React from 'react';
import { Link } from 'react-router-dom';
import { StopOutlined } from '@ant-design/icons';
import './BlockedPage.css';

/**
 * Сторінка для заблокованого користувача. На неї ведуть відповіді 403 з кодом user_blocked (див. httpClient):
 * після неї токенів у сховищі вже немає, тож це публічний маршрут без ProtectedRoute.
 */
const BlockedPage: React.FC = () => {
  return (
    <div className="blocked-page">
      <div className="blocked-card">
        <span className="blocked-icon">
          <StopOutlined />
        </span>
        <h2>Обліковий запис заблоковано</h2>
        <p>
          Ви не можете виконувати жодних дій у застосунку. Якщо ви вважаєте, що це помилка, зверніться до
          адміністратора.
        </p>
        <Link to="/login" className="blocked-link">
          До сторінки входу
        </Link>
      </div>
    </div>
  );
};

export default BlockedPage;
