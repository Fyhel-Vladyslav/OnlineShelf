import React from 'react';
import Header from '../Header/Header';
import FeedbackPrompt from '../FeedbackPrompt/FeedbackPrompt';
import './Layout.css';

interface LayoutProps {
  children: React.ReactNode;
}

const Layout: React.FC<LayoutProps> = ({ children }) => {
  return (
    <div className="layout">
      <Header />
      <main className="main-content">
        {children}
      </main>
      <FeedbackPrompt />
    </div>
  );
};

export default Layout;
