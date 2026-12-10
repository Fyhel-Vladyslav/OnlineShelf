import React from 'react';
import { Alert, Button, Card, Col, Empty, Row, Space, Spin, Tag, Typography } from 'antd';
import { ShoppingCartOutlined } from '@ant-design/icons';
import { useNavigate } from 'react-router-dom';
import { slotLabels, type OutfitSlot } from '@/api/offers/offersApi';
import type { PurchaseHint } from '@/pages/purchase/purchaseHint';
import { getUserRoles, hasPremiumAccess } from '@/hooks/jwtauth/getUserRoles';
import type { SuggestionItem, SuggestionMissingItem } from '@/api/offers/suggestionsApi';
import { ReferenceImage } from '@/components/ReferenceImage/ReferenceImage';
import { useTypeOptions } from '@/hooks/items/useTypeOptions';
import { useSuggestions } from '@/hooks/offers/useSuggestions';
import { PURCHASE_CHECK_ENABLED } from '@/utils/features';
import LightSurface from './LightSurface';

const { Text } = Typography;

// Сервер віддає назву слота рядком (OutfitSlot), словник підписів типізовано за ключами OutfitSlot
const slotName = (slot: string) => (slotLabels as Record<string, string>)[slot] ?? slot;

interface GapSuggestionsProps {
  userId: string | null;
  topN: number;
}

/**
 * Крок «Чого бракує»: схвалені еталонні образи дизайнера і речі з гардероба, які відсутні.
 * Порядок порад задає модель лише всередині групи з однаковою кількістю відсутніх речей,
 * тож абсолютного скору не показуємо.
 */
const GapSuggestions: React.FC<GapSuggestionsProps> = ({ userId, topN }) => {
  const { data, isLoading, isError } = useSuggestions(userId, topN, true);
  const { typeLabel } = useTypeOptions();
  // Кнопка перевірки покупки лише для тих, кому вона доступна; ролі читаємо з токена один раз, а не в кожній картці
  const canCheckPurchase = PURCHASE_CHECK_ENABLED && hasPremiumAccess(getUserRoles());

  if (!userId) {
    return <Alert type="warning" showIcon message="Немає ідентифікатора користувача. Увійдіть у систему." />;
  }
  if (isLoading) {
    return <Spin />;
  }
  if (isError) {
    return <Alert type="error" showIcon message="Не вдалося отримати поради." />;
  }

  const suggestions = data?.suggestions ?? [];

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Text type="secondary">
        Поради з'являються, коли гардероб збігається з еталонним образом, а бракує однієї-двох речей. Погода і сезон
        тут не враховуються.
      </Text>

      {data?.warnings.map((w, i) => <Alert key={i} type="info" showIcon message={w} />)}

      {suggestions.length === 0 ? (
        <Empty description="Порад поки немає" />
      ) : (
        <Row gutter={[16, 16]}>
          {suggestions.map((s) => (
            <Col key={s.outfitId + s.missing.map((m) => m.slot).join()} xs={24} sm={12} lg={8}>
              <SuggestionCard suggestion={s} typeLabel={typeLabel} canCheckPurchase={canCheckPurchase} />
            </Col>
          ))}
        </Row>
      )}
    </Space>
  );
};

const SuggestionCard: React.FC<{
  suggestion: SuggestionItem;
  typeLabel: (key: number) => string;
  canCheckPurchase: boolean;
}> = ({ suggestion, typeLabel, canCheckPurchase }) => {
  const navigate = useNavigate();
  const hasBoxes = suggestion.imageWidth != null && suggestion.imageHeight != null;

  return (
    <LightSurface>
      <Card size="small" title="Докупити для образу">
        <div style={{ position: 'relative', width: '100%', background: '#eee', borderRadius: 4, overflow: 'hidden' }}>
          <ReferenceImage
            name={suggestion.bigImage}
            alt="Еталонний образ"
            style={{ display: 'block', width: '100%', height: 'auto' }}
            loading="lazy"
          />
          {hasBoxes && suggestion.missing.map((m, i) => (
            <MissingBox
              key={i}
              missing={m}
              width={suggestion.imageWidth!}
              height={suggestion.imageHeight!}
              label={`${slotName(m.slot)} · ${typeLabel(m.attributeType)}`}
            />
          ))}
        </div>

        <Space direction="vertical" size={6} style={{ width: '100%', marginTop: 10 }}>
          {suggestion.missing.map((m, i) => (
            <Space key={i} wrap size={8}>
              <Tag color="orange" style={{ marginInlineEnd: 0 }}>
                Докупити: {slotName(m.slot)}, {typeLabel(m.attributeType)}
                {m.colorMain ? `, ${m.colorMain}` : ''}
              </Tag>
              {canCheckPurchase && (
                <Button
                  size="small"
                  icon={<ShoppingCartOutlined />}
                  onClick={() => navigate('/purchase-check', {
                    state: {
                      hint: { slot: m.slot as OutfitSlot, attributeType: m.attributeType, colorMain: m.colorMain } satisfies PurchaseHint,
                    },
                  })}
                >
                  Перевірити покупку
                </Button>
              )}
            </Space>
          ))}
          {suggestion.matched.length > 0 && (
            <Text type="secondary">
              У гардеробі вже є: {suggestion.matched.map((m) => m.name).join(', ')}
            </Text>
          )}
        </Space>
      </Card>
    </LightSurface>
  );
};

/** Рамка відсутньої речі у відсотках від розмірів еталонного фото. */
const MissingBox: React.FC<{ missing: SuggestionMissingItem; width: number; height: number; label: string }> = ({
  missing,
  width,
  height,
  label,
}) => (
  <div
    title={label}
    style={{
      position: 'absolute',
      left: `${(missing.box.x1 / width) * 100}%`,
      top: `${(missing.box.y1 / height) * 100}%`,
      width: `${((missing.box.x2 - missing.box.x1) / width) * 100}%`,
      height: `${((missing.box.y2 - missing.box.y1) / height) * 100}%`,
      border: '2px dashed #fa8c16',
      boxSizing: 'border-box',
      pointerEvents: 'none',
    }}
  >
    <span style={{ position: 'absolute', top: 0, left: 0, background: '#fa8c16', color: 'white', fontSize: 11, padding: '0 4px' }}>
      {label}
    </span>
  </div>
);

export default GapSuggestions;
