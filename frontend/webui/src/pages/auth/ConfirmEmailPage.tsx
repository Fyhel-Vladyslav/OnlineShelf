import React, { useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { CheckCircleOutlined, CloseCircleOutlined, LoadingOutlined } from '@ant-design/icons';
import type { AxiosError } from 'axios';
import { userApi } from '@/api/users/userApi';
import './EmailPages.css';

type Phase = 'loading' | 'done' | 'error';

/** Сторінка, на яку веде посилання з листа (?token=...). Публічна: токена доступу в користувача може й не бути. */
const ConfirmEmailPage: React.FC = () => {
  const [params] = useSearchParams();
  const token = params.get('token') ?? '';
  const [phase, setPhase] = useState<Phase>(token ? 'loading' : 'error');
  const [message, setMessage] = useState(token ? '' : 'У посиланні немає токена підтвердження.');
  // StrictMode викликає ефект двічі, а токен одноразовий: другий виклик показав би помилку
  const started = useRef(false);

  useEffect(() => {
    if (!token || started.current) return;
    started.current = true;
    userApi
      .confirmEmail(token)
      .then(() => setPhase('done'))
      .catch((error: AxiosError<{ message?: string }>) => {
        setPhase('error');
        setMessage(error.response?.data?.message ?? 'Не вдалося підтвердити пошту. Спробуйте пізніше.');
      });
  }, [token]);

  return (
    <div className="email-page">
      <div className="email-card">
        <span className={`email-icon${phase === 'error' ? ' is-error' : ''}`}>
          {phase === 'loading' && <LoadingOutlined />}
          {phase === 'done' && <CheckCircleOutlined />}
          {phase === 'error' && <CloseCircleOutlined />}
        </span>
        {phase === 'loading' && <h2>Підтверджуємо пошту…</h2>}
        {phase === 'done' && (
          <>
            <h2>Пошту підтверджено</h2>
            <p>Обліковий запис активовано. Тепер можна користуватися застосунком.</p>
            <Link to="/login" className="email-btn is-primary">
              Увійти
            </Link>
          </>
        )}
        {phase === 'error' && (
          <>
            <h2>Не вдалося підтвердити</h2>
            <p>{message}</p>
            <Link to="/verify-email" className="email-btn is-primary">
              Надіслати новий лист
            </Link>
          </>
        )}
      </div>
    </div>
  );
};

export default ConfirmEmailPage;
