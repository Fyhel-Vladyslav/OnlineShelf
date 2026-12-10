import type { FC } from "react";
import { Alert, Card, Col, Empty, Row, Space, Tag, Typography } from "antd";
import { slotLabels, type OutfitSlot } from "@/api/offers/offersApi";
import type { PurchaseCheckResponse, SimilarItem } from "@/api/offers/purchaseCheckApi";
import { ReferenceImage } from "@/components/ReferenceImage/ReferenceImage";
import { useImage } from "@/hooks/items/useImage";
import noImage from "@/assets/images/noPhotoLoaded.jpg";
import LightSurface from "@/pages/outfits/components/LightSurface";
import { OutfitItemView } from "@/pages/outfits/components/OutfitResults";
import styles from "@/pages/outfits/OutfitOfferPage.module.css";

const { Text } = Typography;

const slotName = (slot: string) => slotLabels[slot as OutfitSlot] ?? slot;

type Props = {
  result: PurchaseCheckResponse;
  /** Локальне прев'ю кандидата: у відповіді його зображення немає, підставляємо за `candidateItemId`. */
  candidatePreview: string;
};

/**
 * Лише факти без вердикту «купувати / не купувати» і без абсолютних оцінок: скори речей з фото і з гардероба
 * не порівнювані між собою.
 */
const PurchaseFacts: FC<Props> = ({ result, candidatePreview }) => {
  const { stats, outfits, duplicates, closesGaps, warnings } = result;

  return (
    <Space direction="vertical" size={16} style={{ width: "100%" }}>
      {warnings.map((w, i) => <Alert key={i} type="warning" showIcon message={w} />)}

      <Space direction="vertical" size={4}>
        <Typography.Title level={4} style={{ margin: 0 }}>
          {stats.enteringTop > 0
            ? `Входить у ${stats.enteringTop} з ${stats.topK} найкращих образів`
            : "Не входить у топ жодного образу"}
        </Typography.Title>
        <Text type="secondary">
          {stats.partnerSlots.length > 0 && <>Образи складаються з: {stats.partnerSlots.map(slotName).join(", ")}. </>}
          Речей того ж типу в гардеробі: {stats.sameSlotItems}.
        </Text>
      </Space>

      {duplicates.length > 0 && (
        <Space direction="vertical" size={8}>
          <Text strong>У гардеробі вже є схожа річ</Text>
          <Space wrap size={12}>
            {duplicates.map((d) => <SimilarItemCard key={d.itemId} item={d} />)}
          </Space>
        </Space>
      )}

      {closesGaps.length > 0 && (
        <Space direction="vertical" size={8} style={{ width: "100%" }}>
          <Text strong>Закриває образ-еталон</Text>
          <Row gutter={[16, 16]}>
            {closesGaps.map((g) => (
              <Col key={`${g.outfitId}-${g.slot}`} xs={24} sm={12} lg={8}>
                <LightSurface>
                  <Card size="small" title={`Бракувало: ${slotName(g.slot)}`}>
                    <ReferenceImage
                      name={g.bigImage}
                      alt="Еталонний образ"
                      style={{ display: "block", width: "100%", height: "auto", borderRadius: 4 }}
                      loading="lazy"
                    />
                  </Card>
                </LightSurface>
              </Col>
            ))}
          </Row>
        </Space>
      )}

      {outfits.length > 0 ? (
        <Space direction="vertical" size={8} style={{ width: "100%" }}>
          <Text strong>Образи з цією річчю</Text>
          <div className={styles.outfitGrid}>
            {outfits.map((outfit) => (
              <LightSurface key={outfit.outfitKey}>
                <Card size="small" title={`Місце серед образів: ${outfit.rank}`}>
                  <div className={styles.outfitItems}>
                    {outfit.items.map((item) => (
                      <OutfitItemView
                        key={item.itemId}
                        item={item}
                        imageSrc={item.itemId === result.candidateItemId ? candidatePreview : undefined}
                        virtualLabel={item.itemId === result.candidateItemId ? "Нова річ" : null}
                      />
                    ))}
                  </div>
                </Card>
              </LightSurface>
            ))}
          </div>
        </Space>
      ) : (
        <Empty description="Жодного образу з цією річчю скласти не вдалося" />
      )}

      <Text type="secondary" style={{ fontSize: 12 }}>
        Перевірено за {result.elapsedMs} мс. Це лише факти, а не порада купувати чи ні.
      </Text>
    </Space>
  );
};

const SimilarItemCard: FC<{ item: SimilarItem }> = ({ item }) => {
  const { data: imageUrl } = useImage(item.bigImage ?? undefined);
  return (
    <LightSurface>
      <Card size="small" style={{ width: 140 }} styles={{ body: { padding: 8, textAlign: "center" } }}>
        <img
          src={imageUrl ?? noImage}
          alt={item.name}
          className={styles.outfitImage}
        />
        <div className={styles.itemName} title={item.name}>{item.name}</div>
        <Tag style={{ marginInlineEnd: 0 }}>{Math.round(item.similarity * 100)}% схожість</Tag>
      </Card>
    </LightSurface>
  );
};

export default PurchaseFacts;
