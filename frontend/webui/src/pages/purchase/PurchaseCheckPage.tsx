import { useEffect, useState, type FC } from "react";
import { Alert, Button, ConfigProvider, Select, Space, Spin, Tag, Typography } from "antd";
import { useLocation } from "react-router-dom";
import { slotLabels } from "@/api/offers/offersApi";
import type { PurchaseCheckResponse, PurchaseCheckStatus } from "@/api/offers/purchaseCheckApi";
import { useTypeOptions } from "@/hooks/items/useTypeOptions";
import { getPurchaseCheckErrorMessage, usePurchaseCheck } from "@/hooks/offers/usePurchaseCheck";
import styles from "@/pages/outfits/OutfitOfferPage.module.css";
import { pageTheme } from "@/pages/outfits/outfitTheme";
import LightSurface from "@/pages/outfits/components/LightSurface";
import CandidateUpload from "./components/CandidateUpload";
import PurchaseFacts from "./components/PurchaseFacts";
import type { PurchaseHint } from "./purchaseHint";
import type { ResizedImage } from "./resizeImage";

const { Title, Text } = Typography;

/** Після цього часу показуємо пояснення: перший виклик розпізнавання після простою може тривати пів хвилини. */
const SLOW_HINT_MS = 6000;

const statusMessages: Record<Exclude<PurchaseCheckStatus, "Ok">, string> = {
  NoClothingFound: "На фото не вдалося знайти одяг. Спробуйте фото однієї речі на однотонному тлі.",
  UnknownType: "Не вдалося визначити тип речі. Оберіть його зі списку нижче.",
  UnsupportedSlot: "Аксесуари поки що не перевіряються. Якщо тип визначено хибно, оберіть інший.",
  WardrobeTooSmall: "У гардеробі немає речей інших типів, тож образів скласти не вдалося. Додайте більше речей.",
};

const SlowHint: FC = () => {
  const [show, setShow] = useState(false);
  useEffect(() => {
    const t = setTimeout(() => setShow(true), SLOW_HINT_MS);
    return () => clearTimeout(t);
  }, []);
  return show ? <Text type="secondary">Розпізнавання може тривати до пів хвилини, якщо сервіс щойно запустився.</Text> : null;
};

type Photo = ResizedImage & { previewUrl: string };

/** Сторінка «Чи купувати?»: фото речі, яку збираються купити, і факти про те, як вона вписується в гардероб. */
const PurchaseCheckPage: FC = () => {
  const [photo, setPhoto] = useState<Photo | null>(null);
  const [typeOverride, setTypeOverride] = useState<number>();
  // Підказка з порад «Докупити» (FR-5): що саме шукає користувач
  const hint = (useLocation().state as { hint?: PurchaseHint } | null)?.hint;
  const check = usePurchaseCheck();
  const { typeOptions, typeLabel } = useTypeOptions();

  // Прев'ю живе в object URL: звільняємо його, коли фото змінюється чи сторінка закривається
  useEffect(() => () => { if (photo) URL.revokeObjectURL(photo.previewUrl); }, [photo]);

  const run = (image: ResizedImage, attributeType?: number) =>
    check.mutate({ photo: image.blob, fileName: image.fileName, attributeType });

  const handleNewPhoto = (image: ResizedImage) => {
    setPhoto({ ...image, previewUrl: URL.createObjectURL(image.blob) });
    setTypeOverride(undefined);
    check.reset();
    run(image);
  };

  const handleTypeChange = (key: number) => {
    if (!photo) return;
    setTypeOverride(key);
    run(photo, key);
  };

  const reset = () => {
    setPhoto(null);
    setTypeOverride(undefined);
    check.reset();
  };

  const result: PurchaseCheckResponse | undefined = check.data;
  const slotMismatch = hint != null && result?.detected != null && result.detected.slot !== hint.slot;
  const detectedType = typeOverride ?? result?.detected?.attributeType;
  const showTypeSelect = !!photo && (result != null || typeOverride != null);

  return (
    <ConfigProvider theme={pageTheme}>
      <div className={styles.page}>
        <Title level={2}>Чи купувати?</Title>
        <Text type="secondary">
          Завантажте фото речі, яку збираєтесь купити: покажемо, у скількох образах із вашого гардероба вона зможе
          брати участь і чи немає вже схожої речі.
        </Text>

        <Space direction="vertical" size={16} style={{ width: "100%", marginTop: 16 }}>
          {hint && (
            <Alert
              type="info"
              showIcon
              message={`Ви шукаєте: ${slotLabels[hint.slot] ?? hint.slot}, ${typeLabel(hint.attributeType)}${hint.colorMain ? `, ${hint.colorMain}` : ''}`}
              description="Завантажте фото такої речі, щоб побачити, як вона впишеться у ваш гардероб."
            />
          )}

          {slotMismatch && hint && (
            <Alert
              type="warning"
              showIcon
              message={`Розпізнана річ належить до іншого слота, ніж пропонував підбір (${slotLabels[hint.slot] ?? hint.slot}). Перевірте тип нижче.`}
            />
          )}

          {!photo && <CandidateUpload disabled={check.isPending} onReady={handleNewPhoto} />}

          {photo && (
            <Space align="start" size={16} wrap>
              <img
                src={photo.previewUrl}
                alt="Фото речі"
                style={{ width: 180, aspectRatio: "3 / 4", objectFit: "contain", borderRadius: 8, background: "#fafafa" }}
              />
              <Space direction="vertical" size={8}>
                {result?.detected && (
                  <Space wrap>
                    <Tag>{typeLabel(result.detected.attributeType)}</Tag>
                    {result.detected.colorMain && <Tag>{result.detected.colorMain}</Tag>}
                  </Space>
                )}
                {showTypeSelect && (
                  <Space direction="vertical" size={4}>
                    <Text type="secondary">Тип речі (змініть, якщо розпізнано хибно)</Text>
                    <LightSurface>
                      <Select
                        style={{ minWidth: 260 }}
                        showSearch
                        optionFilterProp="label"
                        placeholder="Оберіть тип"
                        value={detectedType != null && typeOptions.some((o) => o.key === detectedType) ? detectedType : undefined}
                        options={typeOptions.map((o) => ({ value: o.key, label: o.value }))}
                        onChange={handleTypeChange}
                        disabled={check.isPending}
                      />
                    </LightSurface>
                  </Space>
                )}
                <Button onClick={reset} disabled={check.isPending}>Інше фото</Button>
              </Space>
            </Space>
          )}

          {check.isPending && (
            <Space direction="vertical" size={4}>
              <Space><Spin /> <Text>Перевіряємо…</Text></Space>
              <SlowHint />
            </Space>
          )}

          {check.isError && (
            <Alert type="error" showIcon message="Не вдалося виконати перевірку" description={getPurchaseCheckErrorMessage(check.error)} />
          )}

          {result && photo && !check.isPending && (
            result.status === "Ok"
              ? <PurchaseFacts result={result} candidatePreview={photo.previewUrl} />
              : <Alert type="info" showIcon message={statusMessages[result.status]} />
          )}
        </Space>
      </div>
    </ConfigProvider>
  );
};

export default PurchaseCheckPage;
