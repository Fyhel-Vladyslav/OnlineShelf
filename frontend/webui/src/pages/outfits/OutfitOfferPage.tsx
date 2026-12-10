import React, { useCallback, useEffect, useState } from 'react';
import { Alert, Button, ConfigProvider, Steps, Typography } from 'antd';
import { ThunderboltOutlined } from '@ant-design/icons';
import { isAxiosError } from 'axios';
import type { GenerateOutfitsRequest } from '@/api/offers/offersApi';
import { authService } from '@/hooks/jwtauth/AuthService';
import { getGenerateErrorMessages, useGenerateOutfits } from '@/hooks/offers/useGenerateOutfits';
import { useSuggestions } from '@/hooks/offers/useSuggestions';
import { useNotification } from '@/notification/useNotification';
import ContextStep, { type GeoStatus } from './components/ContextStep';
import ItemPickerStep from './components/ItemPickerStep';
import GapSuggestions from './components/GapSuggestions';
import OutfitResults from './components/OutfitResults';
import type { Coords } from './outfitPresentation';
import styles from './OutfitOfferPage.module.css';
import { pageTheme } from './outfitTheme';

const { Title } = Typography;

const STEP_CONTEXT = 0;
const STEP_INCLUDE = 1;
const STEP_EXCLUDE = 2;
const STEP_REFERENCE = 3; // поради Gap Analysis за схваленими еталонами дизайнера
const STEP_RESULTS = 4;

const toggleId = (ids: string[], id: string) =>
  ids.includes(id) ? ids.filter((x) => x !== id) : [...ids, id];

// Додає або прибирає кілька речей разом (чекбокс полиці), без дублікатів
const setManyIds = (ids: string[], itemIds: string[], selected: boolean) =>
  selected
    ? [...ids, ...itemIds.filter((id) => !ids.includes(id))]
    : ids.filter((id) => !itemIds.includes(id));

const OutfitOfferPage: React.FC = () => {
  const [step, setStep] = useState(STEP_CONTEXT);

  // Context
  const [coords, setCoords] = useState<Coords | null>(null);
  const [geoStatus, setGeoStatus] = useState<GeoStatus>('idle');
  const [geoError, setGeoError] = useState<string>();
  const [skipLocation, setSkipLocation] = useState(false);
  const [onlyFavorite, setOnlyFavorite] = useState(false);
  const [topN, setTopN] = useState(5);

  // Include / Exclude
  const [includeIds, setIncludeIds] = useState<string[]>([]);
  const [excludeIds, setExcludeIds] = useState<string[]>([]);

  const generate = useGenerateOutfits();
  const { notify } = useNotification();
  const userId = authService.getUserId();

  // Поради потрібні й самій сторінці (той самий ключ кешу, що в GapSuggestions): щоб знати, чи є що показувати на кроці
  // «Чого бракує». Якщо немає, після генерації користувача одразу переносить на «Результати»
  const suggestions = useSuggestions(userId, topN, step === STEP_REFERENCE);

  // true від натискання «Згенерувати» до моменту, коли користувач залишив крок «Чого бракує» чи пішов на «Результати»;
  // без цього прапорця перехід на крок через Steps не мав би побічних дій
  const [autoAdvance, setAutoAdvance] = useState(false);

  const locate = useCallback(() => {
    if (!('geolocation' in navigator)) {
      setGeoStatus('unsupported');
      setGeoError('Браузер не підтримує геолокацію.');
      return;
    }

    setGeoStatus('locating');
    navigator.geolocation.getCurrentPosition(
      (position) => {
        setCoords({ latitude: position.coords.latitude, longitude: position.coords.longitude });
        setGeoStatus('located');
        setGeoError(undefined);
      },
      (error) => {
        setGeoStatus('error');
        setGeoError(error.code === error.PERMISSION_DENIED
          ? 'Доступ до геолокації заборонено. Введіть координати вручну або продовжіть без локації.'
          : 'Не вдалося отримати координати. Введіть їх вручну або продовжіть без локації.');
      },
      { timeout: 10000, maximumAge: 1000 * 60 * 30 },
    );
  }, []);

  useEffect(() => {
    locate();
  }, [locate]);

  // Запит за поточним станом майстра; null, якщо не вдалося визначити користувача
  const buildRequest = (): GenerateOutfitsRequest | null => {
    if (!userId) return null;

    const location = skipLocation ? null : coords;
    return {
      userId,
      // Координати передаються або обидві, або жодна
      ...(location && { latitude: location.latitude, longitude: location.longitude }),
      includeItemIds: includeIds,
      excludeItemIds: excludeIds,
      onlyFavorite,
      topN,
    };
  };

  const requestOrNotify = (): GenerateOutfitsRequest | null => {
    const request = buildRequest();
    if (!request) {
      notify({ text: 'Не вдалося визначити користувача. Увійдіть у систему знову.', code: 401, time: 6000 });
    }
    return request;
  };

  const runGenerate = (request: GenerateOutfitsRequest) => {
    generate.mutate(request, { onSuccess: () => setStep(STEP_RESULTS) });
  };

  // «Згенерувати» (кроки 1–3): запускає генерацію й веде на «Чого бракує», де йдуть поради. Поки образи рахуються,
  // користувач бачить поради; якщо їх немає, ефект нижче сам переходить на «Результати»
  const handleGenerate = () => {
    const request = requestOrNotify();
    if (!request) return;

    setAutoAdvance(true);
    setStep(STEP_REFERENCE);
    generate.mutate(request);
  };

  // Образи вже згенеровано за поточними виборами: «Далі» лише відкриває їх. Інакше (вибір змінено через Steps або
  // генерація впала) генеруємо наново й після успіху переходимо на «Результати»
  const generatedForCurrentChoices =
    generate.isSuccess && JSON.stringify(generate.variables) === JSON.stringify(buildRequest());

  const handleReferenceNext = () => {
    if (generatedForCurrentChoices) {
      setStep(STEP_RESULTS);
      return;
    }

    const request = requestOrNotify();
    if (request) runGenerate(request);
  };

  const handleRegenerate = () => {
    if (generate.variables) runGenerate(generate.variables);
  };

  useEffect(() => {
    if (!autoAdvance) return;

    if (step !== STEP_REFERENCE) {
      setAutoAdvance(false);
    } else if (generate.isSuccess && suggestions.isSuccess && suggestions.data.suggestions.length === 0) {
      setAutoAdvance(false);
      setStep(STEP_RESULTS);
    }
  }, [autoAdvance, step, generate.isSuccess, suggestions.isSuccess, suggestions.data]);

  const hasResult = !!generate.data;

  const stepItems = [
    { title: 'Контекст', description: 'Погода, сезон' },
    { title: 'Включити', description: includeIds.length ? `Обрано: ${includeIds.length}` : 'Обов\'язкові речі' },
    { title: 'Виключити', description: excludeIds.length ? `Обрано: ${excludeIds.length}` : 'Небажані речі' },
    { title: 'Чого бракує', description: 'Поради з еталонів' },
    { title: 'Результати', disabled: !hasResult },
  ];

  return (
    <ConfigProvider theme={pageTheme}>
    <div className={styles.page}>
      <Title level={2}>Підбір образу</Title>

      <Steps
        className={styles.steps}
        current={step}
        onChange={setStep}
        items={stepItems}
      />

      {step === STEP_CONTEXT && (
        <ContextStep
          coords={coords}
          geoStatus={geoStatus}
          geoError={geoError}
          skipLocation={skipLocation}
          onlyFavorite={onlyFavorite}
          topN={topN}
          onLocate={locate}
          onManualCoords={(manual) => {
            setCoords(manual);
            setGeoError(undefined);
          }}
          onSkipLocationChange={setSkipLocation}
          onOnlyFavoriteChange={setOnlyFavorite}
          onTopNChange={setTopN}
        />
      )}

      {step === STEP_INCLUDE && (
        <ItemPickerStep
          mode="include"
          selectedIds={includeIds}
          blockedIds={excludeIds}
          onToggle={(id) => setIncludeIds((ids) => toggleId(ids, id))}
          onSetMany={(itemIds, selected) => setIncludeIds((ids) => setManyIds(ids, itemIds, selected))}
          onClear={() => setIncludeIds([])}
        />
      )}

      {step === STEP_EXCLUDE && (
        <ItemPickerStep
          mode="exclude"
          selectedIds={excludeIds}
          blockedIds={includeIds}
          onToggle={(id) => setExcludeIds((ids) => toggleId(ids, id))}
          onSetMany={(itemIds, selected) => setExcludeIds((ids) => setManyIds(ids, itemIds, selected))}
          onClear={() => setExcludeIds([])}
        />
      )}

      {step === STEP_REFERENCE && <GapSuggestions userId={userId} topN={topN} />}

      {step === STEP_RESULTS && generate.data && (
        <OutfitResults result={generate.data} isPending={generate.isPending} onRegenerate={handleRegenerate} />
      )}

      {/* Помилка останньої генерації повністю (нотифікація обрізає довгий текст) */}
      {generate.isError && (
        <Alert
          style={{ marginTop: 16 }}
          type={isAxiosError(generate.error) && generate.error.response?.status === 400 ? 'warning' : 'error'}
          showIcon
          message="Не вдалося згенерувати образи"
          description={getGenerateErrorMessages(generate.error).map((m, i) => <div key={i}>{m}</div>)}
        />
      )}

      {step !== STEP_RESULTS && (
        <div className={styles.footer}>
          <Button disabled={step === STEP_CONTEXT} onClick={() => setStep(step - 1)}>Назад</Button>
          <div style={{ display: 'flex', gap: 8 }}>
            {step === STEP_REFERENCE ? (
              // Вибір завершено, образи вже рахуються (або порахувались): «Далі» відкриває результати
              <Button
                type="primary"
                onClick={handleReferenceNext}
                loading={generate.isPending}
                disabled={generate.isPending}
              >
                Далі
              </Button>
            ) : (
              <>
                {/* Останній крок вибору («Виключити») далі не веде: лише «Згенерувати» */}
                {step !== STEP_EXCLUDE && <Button onClick={() => setStep(step + 1)}>Далі</Button>}
                <Button
                  type="primary"
                  icon={<ThunderboltOutlined />}
                  onClick={handleGenerate}
                  loading={generate.isPending}
                  disabled={generate.isPending}
                >
                  Згенерувати
                </Button>
              </>
            )}
          </div>
        </div>
      )}
    </div>
    </ConfigProvider>
  );
};

export default OutfitOfferPage;
