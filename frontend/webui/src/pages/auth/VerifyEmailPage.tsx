import React, { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { MailOutlined } from '@ant-design/icons';
import type { AxiosError } from 'axios';
import { userApi } from '@/api/users/userApi';
import { authService } from '@/hooks/jwtauth/AuthService';
import './EmailPages.css';

const COOLDOWN_SECONDS = 60;

/**
 * Сторінка для користувача зі станом New: на неї веде 403 email_not_confirmed (див. httpClient). Тут можна надіслати
 * лист повторно, перевірити, чи пошту вже підтверджено, або вийти. Токени мають бути в сховищі, інакше це гість: на вхід.
 */
const VerifyEmailPage: React.FC = () => {
  const navigate = useNavigate();
  const [cooldown, setCooldown] = useState(0);
  const [busy, setBusy] = useState(false);
  const [status, setStatus] = useState('');

  useEffect(() => {
    if (!authService.getToken()) {
      navigate('/login', { replace: true });
    }
  }, [navigate]);

  useEffect(() => {
    if (cooldown <= 0) return;
    const timer = window.setTimeout(() => setCooldown((c) => c - 1), 1000);
    return () => window.clearTimeout(timer);
  }, [cooldown]);

  const resend = async () => {
    setBusy(true);
    setStatus('');
    try {
      await userApi.resendConfirmation();
      setStatus('Лист надіслано. Перевірте пошту, також папку «Спам».');
      setCooldown(COOLDOWN_SECONDS);
    } catch (error) {
      const response = (error as AxiosError<{ message?: string }>).response;
      if (response?.status === 429) {
        setStatus('Лист уже надсилали нещодавно. Спробуйте за хвилину.');
        setCooldown(COOLDOWN_SECONDS);
      } else if (response?.status === 409) {
        // Пошту вже підтверджено (наприклад, в іншій вкладці)
        navigate('/shelfs', { replace: true });
      } else {
        setStatus(response?.data?.message ?? 'Не вдалося надіслати лист. Спробуйте пізніше.');
      }
    } finally {
      setBusy(false);
    }
  };

  const logout = () => {
    authService.clearTokens();
    navigate('/login', { replace: true });
  };

  return (
    <div className="email-page">
      <div className="email-card">
        <span className="email-icon">
          <MailOutlined />
        </span>
        <h2>Підтвердіть пошту</h2>
        <p>
          Ми надіслали лист із посиланням на вашу адресу. Перейдіть за ним, щоб отримати доступ до застосунку. Поки
          пошту не підтверджено, інші дії недоступні.
        </p>
        <div className="email-status" role="status">
          {status}
        </div>
        <div className="email-actions">
          <button className="email-btn is-primary" onClick={resend} disabled={busy || cooldown > 0}>
            {cooldown > 0 ? `Надіслати ще раз (${cooldown} с)` : 'Надіслати лист ще раз'}
          </button>
          <button className="email-btn" onClick={() => (window.location.href = '/shelfs')}>
            Я вже підтвердив(ла)
          </button>
          <button className="email-btn" onClick={logout}>
            Вийти
          </button>
        </div>
      </div>
    </div>
  );
};

export default VerifyEmailPage;
