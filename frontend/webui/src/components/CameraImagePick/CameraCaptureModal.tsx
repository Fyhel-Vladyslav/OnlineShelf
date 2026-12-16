import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Button, Modal, Space, Spin } from 'antd';
import { CameraOutlined, ReloadOutlined, SwapOutlined } from '@ant-design/icons';

interface CameraCaptureModalProps {
  open: boolean;
  onCancel: () => void;
  // Викликається з готовим знімком; модалку закриває батьківський компонент
  onCapture: (file: File) => void;
}

type FacingMode = 'environment' | 'user';

// Живе відео з камери (getUserMedia) працює лише в secure context: https:// або localhost.
// Якщо його немає (наприклад, сайт відкрито з телефона за http://192.168.x.x), лишаємо
// системну камеру через <input capture>, яка працює без https.
const canUseLiveCamera = () =>
  typeof window !== 'undefined' && window.isSecureContext && !!navigator.mediaDevices?.getUserMedia;

const cameraErrorText = (error: unknown) => {
  const name = (error as { name?: string })?.name;
  if (name === 'NotAllowedError' || name === 'SecurityError') return 'Доступ до камери заборонено. Дозвольте його в налаштуваннях браузера.';
  if (name === 'NotFoundError' || name === 'OverconstrainedError') return 'Камеру не знайдено.';
  if (name === 'NotReadableError') return 'Камера зайнята іншою програмою.';
  return 'Не вдалося увімкнути камеру.';
};

export const CameraCaptureModal: React.FC<CameraCaptureModalProps> = ({ open, onCancel, onCapture }) => {
  const videoRef = useRef<HTMLVideoElement>(null);
  const streamRef = useRef<MediaStream | null>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const [facingMode, setFacingMode] = useState<FacingMode>('environment');
  const [starting, setStarting] = useState(false);
  const [error, setError] = useState<string | undefined>();
  const [shot, setShot] = useState<{ file: File; url: string } | undefined>();

  const liveCamera = canUseLiveCamera();

  const stopStream = useCallback(() => {
    streamRef.current?.getTracks().forEach(track => track.stop());
    streamRef.current = null;
  }, []);

  // Камера працює, лише поки модалка відкрита і знімок ще не зроблено
  useEffect(() => {
    if (!open || shot || !liveCamera) return;

    let cancelled = false;
    setStarting(true);
    setError(undefined);

    navigator.mediaDevices
      .getUserMedia({ video: { facingMode: { ideal: facingMode }, width: { ideal: 1920 }, height: { ideal: 1080 } }, audio: false })
      .then(stream => {
        if (cancelled) {
          stream.getTracks().forEach(track => track.stop());
          return;
        }
        streamRef.current = stream;
        if (videoRef.current) {
          videoRef.current.srcObject = stream;
          videoRef.current.play().catch(() => undefined);
        }
      })
      .catch(err => { if (!cancelled) setError(cameraErrorText(err)); })
      .finally(() => { if (!cancelled) setStarting(false); });

    return () => {
      cancelled = true;
      stopStream();
    };
  }, [open, shot, facingMode, liveCamera, stopStream]);

  // Після закриття модалки прибираємо знімок
  useEffect(() => {
    if (!open) setShot(undefined);
  }, [open]);

  useEffect(() => () => { if (shot) URL.revokeObjectURL(shot.url); }, [shot]);

  const takeShot = () => {
    const video = videoRef.current;
    if (!video || !video.videoWidth) return;

    const canvas = document.createElement('canvas');
    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;
    canvas.getContext('2d')?.drawImage(video, 0, 0, canvas.width, canvas.height);

    canvas.toBlob(blob => {
      if (!blob) { setError('Не вдалося зробити знімок.'); return; }
      const file = new File([blob], `camera-${Date.now()}.jpg`, { type: 'image/jpeg' });
      setShot({ file, url: URL.createObjectURL(blob) });
    }, 'image/jpeg', 0.92);
  };

  const pickFromSystemCamera = () => fileInputRef.current?.click();

  const footer = shot
    ? [
        <Button key="retake" icon={<ReloadOutlined />} onClick={() => setShot(undefined)}>Перезняти</Button>,
        <Button key="use" type="primary" onClick={() => onCapture(shot.file)}>Використати і розпізнати</Button>,
      ]
    : [
        <Button key="cancel" onClick={onCancel}>Скасувати</Button>,
        liveCamera && !error && (
          <Button key="shot" type="primary" icon={<CameraOutlined />} disabled={starting} onClick={takeShot}>Зробити знімок</Button>
        ),
      ];

  return (
    <Modal open={open} title="Фото з камери" onCancel={onCancel} footer={footer} destroyOnClose width={720} centered>
      <div style={{ position: 'relative', width: '100%', minHeight: 240, background: '#111', borderRadius: 8, overflow: 'hidden', display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
        {shot ? (
          <img src={shot.url} alt="Знімок" style={{ width: '100%', display: 'block' }} />
        ) : liveCamera && !error ? (
          <>
            <video ref={videoRef} playsInline muted style={{ width: '100%', display: 'block' }} />
            {starting && <Spin style={{ position: 'absolute' }} />}
            <Button
              icon={<SwapOutlined />}
              title="Перемкнути камеру"
              onClick={() => setFacingMode(mode => (mode === 'environment' ? 'user' : 'environment'))}
              style={{ position: 'absolute', top: 10, right: 10 }}
            />
          </>
        ) : (
          <Space direction="vertical" align="center" style={{ color: 'white', padding: 24, textAlign: 'center' }}>
            <span>{error ?? 'Живе відео з камери доступне лише через https або localhost.'}</span>
            <Button icon={<CameraOutlined />} onClick={pickFromSystemCamera}>Відкрити камеру пристрою</Button>
          </Space>
        )}
      </div>

      {/* На телефоні відкриває системну камеру, на комп'ютері — вибір файлу */}
      <input
        ref={fileInputRef}
        type="file"
        accept="image/*"
        capture="environment"
        style={{ display: 'none' }}
        onChange={e => {
          const file = e.target.files?.[0];
          e.target.value = '';
          if (file) onCapture(file);
        }}
      />
    </Modal>
  );
};

export default CameraCaptureModal;
