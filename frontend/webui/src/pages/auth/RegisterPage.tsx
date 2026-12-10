import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import type { AxiosError } from 'axios';
import { userApi } from '@/api/users/userApi';
import './RegisterPage.css';

const RegisterPage: React.FC = () => {
  const [formData, setFormData] = useState({
    login: '',
    email: '',
    password: '',
    confirmPassword: '',
  });
  const [errors, setErrors] = useState({
    login: '',
    email: '',
    password: '',
    confirmPassword: '',
  });

  const validateEmail = (email: string) => {
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    return emailRegex.test(email);
  };

  const validatePassword = (password: string) => {
    return password.length >= 6;
  };

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    setFormData(prev => ({
      ...prev,
      [name]: value,
    }));

    // Clear error when user starts typing
    if (errors[name as keyof typeof errors]) {
      setErrors(prev => ({
        ...prev,
        [name]: '',
      }));
    }
  };

  const [submitting, setSubmitting] = useState(false);
  const [formError, setFormError] = useState('');
  const [registeredEmail, setRegisteredEmail] = useState('');

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();

    let newErrors = { login: '', email: '', password: '', confirmPassword: '' };

    if (formData.login.trim().length < 3) {
      newErrors.login = 'Логін має містити щонайменше 3 символи';
    }

    if (!validateEmail(formData.email)) {
      newErrors.email = 'Введіть дійсну адресу електронної пошти';
    }

    if (!validatePassword(formData.password)) {
      newErrors.password = 'Пароль має містити щонайменше 6 символів';
    }

    if (formData.password !== formData.confirmPassword) {
      newErrors.confirmPassword = 'Паролі не збігаються';
    }

    setErrors(newErrors);

    if (!newErrors.login && !newErrors.email && !newErrors.password && !newErrors.confirmPassword) {
      setSubmitting(true);
      setFormError('');
      try {
        await userApi.register(formData.login.trim(), formData.email.trim(), formData.password);
        setRegisteredEmail(formData.email.trim());
      } catch (error) {
        const status = (error as AxiosError).response?.status;
        setFormError(
          status === 409
            ? 'Користувач із таким логіном або поштою вже існує'
            : 'Не вдалося зареєструватися. Спробуйте пізніше.'
        );
      } finally {
        setSubmitting(false);
      }
    }
  };

  if (registeredEmail) {
    return (
      <div className="register-page">
        <div className="register-container">
          <h2>Перевірте пошту</h2>
          <p>
            Ми надіслали лист на {registeredEmail}. Перейдіть за посиланням у ньому, щоб підтвердити пошту, а потім
            увійдіть.
          </p>
          <div className="login-link">
            <p><Link to="/login">До сторінки входу</Link></p>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="register-page">
      <div className="register-container">
        <h2>Реєстрація</h2>
        <form onSubmit={handleSubmit} className="register-form">
          <div className="form-group">
            <label htmlFor="login">Логін</label>
            <input
              type="text"
              id="login"
              name="login"
              value={formData.login}
              onChange={handleChange}
              className={errors.login ? 'error' : ''}
              placeholder="Введіть логін"
            />
            {errors.login && <span className="error-message">{errors.login}</span>}
          </div>

          <div className="form-group">
            <label htmlFor="email">Електронна пошта</label>
            <input
              type="email"
              id="email"
              name="email"
              value={formData.email}
              onChange={handleChange}
              className={errors.email ? 'error' : ''}
              placeholder="Введіть пошту"
            />
            {errors.email && <span className="error-message">{errors.email}</span>}
          </div>

          <div className="form-group">
            <label htmlFor="password">Пароль</label>
            <input
              type="password"
              id="password"
              name="password"
              value={formData.password}
              onChange={handleChange}
              className={errors.password ? 'error' : ''}
              placeholder="Введіть пароль"
            />
            {errors.password && <span className="error-message">{errors.password}</span>}
          </div>

          <div className="form-group">
            <label htmlFor="confirmPassword">Підтвердьте пароль</label>
            <input
              type="password"
              id="confirmPassword"
              name="confirmPassword"
              value={formData.confirmPassword}
              onChange={handleChange}
              className={errors.confirmPassword ? 'error' : ''}
              placeholder="Повторіть пароль"
            />
            {errors.confirmPassword && <span className="error-message">{errors.confirmPassword}</span>}
          </div>

          {formError && <span className="error-message">{formError}</span>}
          <button type="submit" className="register-btn" disabled={submitting}>Зареєструватися</button>
        </form>

        <div className="login-link">
          <p>Вже є акаунт? <Link to="/login">Увійти</Link></p>
        </div>
      </div>
    </div>
  );
};

export default RegisterPage;
