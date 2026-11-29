import React, { useState } from 'react';
import './SettingsPage.css';

interface Settings {
  email: string;
  parameter1: string;
  parameter2: string;
}

const SettingsPage: React.FC = () => {
  const [settings, setSettings] = useState<Settings>({
    email: 'user@example.com',
    parameter1: 'value1',
    parameter2: 'value2',
  });

  const handleInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    setSettings(prev => ({
      ...prev,
      [name]: value,
    }));
  };

  return (
    <div className="settings-page">
      <div className="settings-container">
        <h2>Налаштування</h2>
        <form className="settings-form">
          <div className="form-group">
            <label htmlFor="email">Електронна пошта</label>
            <input
              type="email"
              id="email"
              name="email"
              value={settings.email}
              onChange={handleInputChange}
              placeholder="Введіть пошту"
            />
          </div>
          <div className="form-group">
            <label htmlFor="parameter1">Параметр 1</label>
            <input
              type="text"
              id="parameter1"
              name="parameter1"
              value={settings.parameter1}
              onChange={handleInputChange}
              placeholder="Введіть параметр 1"
            />
          </div>
          <div className="form-group">
            <label htmlFor="parameter2">Параметр 2</label>
            <input
              type="text"
              id="parameter2"
              name="parameter2"
              value={settings.parameter2}
              onChange={handleInputChange}
              placeholder="Введіть параметр 2"
            />
          </div>
        </form>
      </div>
    </div>
  );
};

export default SettingsPage;
