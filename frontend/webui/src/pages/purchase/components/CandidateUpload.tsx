import { useState, type FC } from "react";
import { Space, Typography, Upload } from "antd";
import { InboxOutlined } from "@ant-design/icons";
import { resizeImage, type ResizedImage } from "../resizeImage";

const ACCEPTED = ["image/jpeg", "image/png", "image/webp"];
// Оригінал читається лише на клієнті й стискається, тож межа ширша за серверні 10 МБ
const MAX_SOURCE_BYTES = 30 * 1024 * 1024;

type Props = {
  disabled: boolean;
  onReady: (image: ResizedImage) => void;
};

/** Завантаження фото кандидата: перевірка формату, стиснення до 1600 px на клієнті, далі `onReady`. */
const CandidateUpload: FC<Props> = ({ disabled, onReady }) => {
  const [error, setError] = useState<string>();
  const [processing, setProcessing] = useState(false);

  const handle = async (file: File) => {
    setError(undefined);
    if (!ACCEPTED.includes(file.type)) {
      setError(file.type === "image/heic" || file.type === "image/heif"
        ? "HEIC не підтримується: збережіть фото як JPEG, PNG або WebP."
        : "Лише JPEG, PNG або WebP.");
      return;
    }
    if (file.size > MAX_SOURCE_BYTES) {
      setError("Файл більший за 30 МБ.");
      return;
    }

    setProcessing(true);
    try {
      onReady(await resizeImage(file));
    } catch {
      setError("Не вдалося обробити фото. Спробуйте інше.");
    } finally {
      setProcessing(false);
    }
  };

  return (
    <Space direction="vertical" size={8} style={{ width: "100%" }}>
      <Upload.Dragger
        accept={ACCEPTED.join(",")}
        multiple={false}
        showUploadList={false}
        disabled={disabled || processing}
        beforeUpload={(file) => {
          void handle(file);
          return false;
        }}
      >
        <p className="ant-upload-drag-icon"><InboxOutlined /></p>
        <p className="ant-upload-text">Перетягніть фото речі або натисніть, щоб обрати</p>
        <p className="ant-upload-hint">Фото однієї речі, краще на однотонному тлі. JPEG, PNG, WebP.</p>
      </Upload.Dragger>
      {error && <Typography.Text type="danger">{error}</Typography.Text>}
    </Space>
  );
};

export default CandidateUpload;
