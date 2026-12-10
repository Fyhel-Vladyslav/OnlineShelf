import React, { useEffect, useRef, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { Button, Modal, Rate, Space, Spin, Tag, Typography } from 'antd';
import { MAX_RATING_WITH_TAGS, type PromptItem, type PromptResponse } from '@/api/personalization/personalizationApi';
import { slotLabels, type OutfitSlot } from '@/api/offers/offersApi';
import { useImage } from '@/hooks/items/useImage';
import { useItem } from '@/hooks/items/useItem';
import { authService } from '@/hooks/jwtauth/AuthService';
import { useFeedbackPrompt, useFeedbackPromptActions, useFeedbackTags } from '@/hooks/personalization/useFeedbackPrompt';
import { useNotification } from '@/notification/useNotification';
import { notificationColours } from '@/notification/notificationColours';
import noImage from '@/assets/images/noPhotoLoaded.jpg';
import { feedbackTagLabel, ratingLabels } from './feedbackTags';
import styles from './FeedbackPrompt.module.css';

const { Text, Paragraph } = Typography;

// Сторінки без входу: поп-ап там не показуємо і prompt не запитуємо
const PUBLIC_PATHS = ['/login', '/register', '/blocked'];

/**
 * Поп-ап «Як вам образ, який ви обрали?»: зʼявляється при відкритті застосунку, якщо сервер має prompt
 * (не частіше за графік 3→7→14 днів). Змонтований у Layout, тож працює на будь-якій сторінці.
 *
 * Порядок викликів: GET prompt (нічого не змінює) → POST shown, коли вікно справді показане →
 * answer або dismiss. Без shown сервер не порахує показ і не зсуне графік.
 */
const FeedbackPrompt: React.FC = () => {
  // pathname змушує перерахувати умову після входу без перезавантаження сторінки
  const { pathname } = useLocation();
  const isAuthenticated = !!authService.getToken() && !PUBLIC_PATHS.includes(pathname);

  const { data: prompt } = useFeedbackPrompt(isAuthenticated);

  // key: для іншого prompt'а оцінка й теги починаються з нуля
  return prompt ? <FeedbackPromptModal key={prompt.promptId} prompt={prompt} /> : null;
};

const FeedbackPromptModal: React.FC<{ prompt: PromptResponse }> = ({ prompt }) => {
  const { markShown, dismiss, answer } = useFeedbackPromptActions();
  const { notify } = useNotification();

  const [rating, setRating] = useState(0);
  const [tags, setTags] = useState<string[]>([]);

  const promptId = prompt.promptId;
  const showTags = rating > 0 && rating <= MAX_RATING_WITH_TAGS;
  const { data: availableTags, isLoading: tagsLoading } = useFeedbackTags(showTags);

  // Показ фіксуємо один раз на prompt (StrictMode запускає ефект двічі; сервер теж ідемпотентний)
  const shownFor = useRef<string | null>(null);
  const { mutate: reportShown } = markShown;
  useEffect(() => {
    if (shownFor.current !== promptId) {
      shownFor.current = promptId;
      reportShown(promptId);
    }
  }, [promptId, reportShown]);

  const handleRating = (value: number) => {
    setRating(value);
    // Теги лише для оцінок 1..3: при підвищенні оцінки вибрані теги скидаємо
    if (value > MAX_RATING_WITH_TAGS) setTags([]);
  };

  const toggleTag = (code: string, checked: boolean) =>
    setTags((current) => (checked ? [...current, code] : current.filter((t) => t !== code)));

  const handleDismiss = () => {
    if (!answer.isPending && !dismiss.isPending) dismiss.mutate(prompt.promptId);
  };

  const handleSubmit = () => {
    answer.mutate(
      { promptId: prompt.promptId, rating, tags: showTags ? tags : [] },
      {
        onSuccess: () => notify({ text: 'Дякуємо за відгук!', colour: notificationColours.Green, time: 4000 }),
        onError: (error) => {
          const status = (error as { response?: { status?: number } }).response?.status;
          // 409: відповідь уже збережена раніше; хук прибрав prompt, окреме повідомлення не потрібне
          if (status !== 409) {
            notify({ text: 'Не вдалося надіслати відгук. Спробуйте ще раз.', colour: notificationColours.Red, time: 6000 });
          }
        },
      },
    );
  };

  return (
    <Modal
      open
      centered
      maskClosable={false}
      title="Як вам образ, який ви обрали?"
      onCancel={handleDismiss}
      footer={(
        <Space>
          <Button onClick={handleDismiss} disabled={answer.isPending} loading={dismiss.isPending}>Пізніше</Button>
          <Button type="primary" onClick={handleSubmit} disabled={rating === 0} loading={answer.isPending}>
            Надіслати
          </Button>
        </Space>
      )}
    >
      <Paragraph type="secondary">
        Ви обрали його {new Date(prompt.tryAt).toLocaleDateString('uk-UA')}. Оцінка допоможе підбирати образи
        саме під вас.
      </Paragraph>

      <div className={styles.items}>
        {prompt.outfit.items.map((item) => <PromptItemView key={item.itemId} item={item} />)}
      </div>

      <div className={styles.rating}>
        <Rate value={rating} onChange={handleRating} tooltips={ratingLabels} style={{ fontSize: 32 }} />
        {rating > 0 && <Text type="secondary">{ratingLabels[rating - 1]}</Text>}
      </div>

      {showTags && (
        <div className={styles.tags}>
          <Text>Що не так? Можна вибрати кілька, але це необов'язково.</Text>
          {tagsLoading ? <Spin size="small" /> : (
            <div className={styles.tagList}>
              {availableTags?.map((tag) => (
                <Tag.CheckableTag
                  key={tag.code}
                  checked={tags.includes(tag.code)}
                  onChange={(checked) => toggleTag(tag.code, checked)}
                >
                  {feedbackTagLabel(tag.code)}
                </Tag.CheckableTag>
              ))}
            </div>
          )}
        </div>
      )}
    </Modal>
  );
};

/**
 * Річ образу. У знімку лише назва й атрибути, тож фото беремо з гардероба за itemId.
 * Видалена річ (404) і віртуальна порада (її немає в гардеробі) показуються без фото.
 */
const PromptItemView: React.FC<{ item: PromptItem }> = ({ item }) => {
  const { data: wardrobeItem } = useItem(item.isVirtual ? undefined : item.itemId);
  const { data: imageUrl } = useImage(wardrobeItem?.bigImage);

  return (
    <div className={styles.item}>
      <img src={imageUrl ?? noImage} alt={item.name} className={styles.itemImage} />
      <Tag style={{ marginTop: 4, marginInlineEnd: 0 }}>{slotLabels[item.slot as OutfitSlot] ?? item.slot}</Tag>
      <div className={styles.itemName} title={item.name}>{item.name}</div>
    </div>
  );
};

export default FeedbackPrompt;
