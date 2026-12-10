import { useEffect, useState } from "react";
import { createPortal } from "react-dom";
import {
  CheckCircleFilled,
  CloseCircleFilled,
  CloseOutlined,
  ExclamationCircleFilled,
  InfoCircleFilled,
} from "@ant-design/icons";
import { notificationStore, type NotificationItem } from "./notificationStore";
import { getNotificationVariant, type NotificationVariant } from "./notificationVariant";

const variantIcons: Record<NotificationVariant, React.ReactNode> = {
  success: <CheckCircleFilled />,
  warning: <ExclamationCircleFilled />,
  error: <CloseCircleFilled />,
  info: <InfoCircleFilled />,
};

export const NotificationRoot = () => {
  const [items, setItems] = useState<NotificationItem[]>([]);

  useEffect(() => {
    return notificationStore.subscribe(setItems);
  }, []);

  return createPortal(
    <div style={containerStyle}>
      {items.map((n) => (
        <NotificationCard key={n.id} item={n} />
      ))}
    </div>,
    document.body
  );
};

const NotificationCard = ({ item: n }: { item: NotificationItem }) => {
  // Поява: з першого кадру картка зсунута вгору, після монтування плавно стає на місце
  const [mounted, setMounted] = useState(false);
  useEffect(() => {
    const frame = requestAnimationFrame(() => setMounted(true));
    return () => cancelAnimationFrame(frame);
  }, []);

  const variant = getNotificationVariant(n);

  return (
    <div
      role={variant === "error" || variant === "warning" ? "alert" : "status"}
      // Наведення миші прибирає сповіщення одразу, не чекаючи його часу показу
      onMouseEnter={() => {
        if (!n.closing) notificationStore.remove(n.id);
      }}
      style={{
        ...notificationStyle,
        background: n.colour,
        opacity: n.closing || !mounted ? 0 : 1,
        transform: n.closing ? "translateY(-20px)" : mounted ? "translateY(0)" : "translateY(-30px)",
      }}
    >
      <span style={iconStyle} aria-hidden="true">{variantIcons[variant]}</span>

      {n.code !== undefined && <span style={codeStyle}>{n.code}</span>}

      <div style={textStyle}>{n.text.slice(0, 100)}</div>

      {n.time === 0 && (
        <button style={closeBtnStyle} onClick={() => notificationStore.remove(n.id)} aria-label="Закрити сповіщення">
          <CloseOutlined />
        </button>
      )}

      {/* Смужка залишку часу: після монтування ширина плавно скорочується до нуля за n.time мс */}
      {n.time > 0 && (
        <span
          style={{
            ...progressStyle,
            width: mounted ? "0%" : "100%",
            transition: `width ${n.time}ms linear`,
          }}
        />
      )}
    </div>
  );
};

const containerStyle: React.CSSProperties = {
  position: "fixed",
  top: 16,
  left: "50%",
  transform: "translateX(-50%)",
  display: "flex",
  flexDirection: "column",
  gap: 8,
  zIndex: 9999,
  pointerEvents: "none",
};

const notificationStyle: React.CSSProperties = {
  position: "relative",
  overflow: "hidden",
  display: "flex",
  alignItems: "center",
  gap: 10,
  color: "#fff",
  borderRadius: 10,
  minWidth: 320,
  maxWidth: "min(92vw, 520px)",
  padding: "10px 14px",
  boxShadow: "0 8px 24px rgba(0,0,0,0.25)",
  pointerEvents: "auto",
  transition: "opacity 250ms ease, transform 250ms ease",
};

// Значок у світлому колі: видно на будь-якому фоні сповіщення
const iconStyle: React.CSSProperties = {
  display: "inline-flex",
  alignItems: "center",
  justifyContent: "center",
  flexShrink: 0,
  width: 30,
  height: 30,
  borderRadius: "50%",
  background: "rgba(255,255,255,0.22)",
  fontSize: 18,
};

const codeStyle: React.CSSProperties = {
  flexShrink: 0,
  padding: "2px 8px",
  borderRadius: 6,
  background: "rgba(0,0,0,0.22)",
  fontWeight: 600,
  fontSize: 13,
};

const textStyle: React.CSSProperties = {
  flex: 1,
  lineHeight: 1.35,
};

const closeBtnStyle: React.CSSProperties = {
  background: "transparent",
  border: "none",
  color: "#fff",
  cursor: "pointer",
  padding: "4px 6px",
  fontSize: 14,
  opacity: 0.85,
};

const progressStyle: React.CSSProperties = {
  position: "absolute",
  left: 0,
  bottom: 0,
  height: 3,
  background: "rgba(255,255,255,0.55)",
};
