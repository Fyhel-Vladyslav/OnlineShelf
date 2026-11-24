# План №5: PersonalizationService (фідбек, «Спробую», персональні множники)

Статус (2026-11-24): чернетка контракту, чекає схвалення. Коду ще немає. UI свідомо поза планом.

## Мета і межі

Збирати сигнали від користувача і перетворювати їх на персональні множники до скору образів.

- **Сигнал 1: «Спробую».** Кнопка під кожним показаним образом. Це вибір одного образу з показаного набору.
- **Сигнал 2: поп-ап.** Не частіше ніж раз на 3 дні при відкритті застосунку. Питає про образи з «Спробую», які ще не оцінені: оцінка 1–5, а для 1–3 теги (мультивибір).
- **Результат:** `PersonalizationService` віддає OutfitOfferService множники за ключами ознак (`item:`, `color:`, `pattern:`, `slot:`). OfferService застосовує їх до скору.
- **Не чіпаємо:** OutfitNetworkService (лише ONNX-модель і штрафи).
- **Не входить:** UI, пуш-сповіщення, авторизація (як і решта проєкту, `userId` поки приходить з тіла запиту), навчання моделі на оцінках.

```
Фронтенд ──generate──► Gateway ──► OutfitOfferService ──GetProfile (gRPC)──► PersonalizationService
   │                                      │  (Network: ScoreOutfits)                   ▲
   │◄── образи + generationId, outfitKey ─┘                                            │
   │                                                                                    │
   ├── «Спробую» (знімок показаного набору) ──► Gateway ──► PersonalizationService ─────┘
   └── при відкритті: GET prompt → відповідь / закриття ───────────┘
```

## Зміни в OutfitOfferService (фаза 0)

Зараз `GenerateOutfitResponse` не містить ідентифікаторів і кольорів, тож знімок «Спробую» не зібрати. Додаємо (адитивно, без поломки клієнтів):

- `generationId` (Guid, на кожен виклик генерації, **не зберігається**);
- `scorerVersion` (рядок, береться з конфігу `OutfitGenerationOptions.ScorerModelVersion`; див. відкрите питання 1);
- для кожного образу: `outfitKey` і `personalMultiplier`;
- для кожної речі: `colorMain`, `colorSecond`, `pattern`.

`outfitKey` = hex-хеш (SHA-256, перші 16 байт) відсортованих `itemId` образу через `|`. Це той самий ключ, що вже використовує `DistinctBy` у `BeamSearchOutfitGenerator`.

## REST (через Gateway, `/personalization/...`)

`userId` зараз у тілі або query; з появою JWT братиметься з токена.

### `POST /personalization/try` — «Спробую»

```jsonc
{
  "userId": "…",
  "generationId": "…",
  "scorerVersion": "…",
  "chosenOutfitKey": "…",
  "outfits": [                         // весь показаний набір, 1..20
    {
      "outfitKey": "…",
      "position": 1,                   // 1-based, порядок показу
      "finalScore": 0.81,
      "personalMultiplier": 1.04,
      "items": [
        { "itemId": "…", "name": "…", "slot": "Top",
          "colorMain": "…", "colorSecond": "…", "pattern": 3, "isVirtual": false }
      ]
    }
  ]
}
```

Відповідь: `200 { eventId, duplicate }` (повторний клік по тій самій парі `generationId` + `chosenOutfitKey` дає `duplicate: true`, як у завантаженні референс-фото).

Валідація: `chosenOutfitKey` присутній у `outfits`; у кожному образі ≥2 речі; `outfitKey` перераховується з `itemId` і має збігатися. Ембедингів у знімку немає.

### `GET /personalization/prompt?userId=…` — чи показувати поп-ап

`200 { promptId, outfit: {items: […]}, tryAt }` або `204`, якщо показувати нічого. Картинки речей фронтенд бере з ShelfsService за `itemId`; у знімку лишається `name`.

### `POST /personalization/prompt/{id}/answer`

`{ "rating": 1..5, "tags": ["colors_clash", …] }`. Теги дозволені лише при `rating ≤ 3`, коди мають бути активні в довіднику. Повторна відповідь на той самий prompt дає `409`.

### `POST /personalization/prompt/{id}/dismiss`

Користувач закрив поп-ап без відповіді.

### `GET /personalization/tags`

Довідник кодів тегів (код, категорія, порядок). Тексти й переклад живуть на фронтенді.

## gRPC (OutfitOfferService → PersonalizationService)

Файл `personalization.proto` у `PersonalizationService/src/PersonalizationService.Host/Protos/`.

```proto
syntax = "proto3";
option csharp_namespace = "PersonalizationService.Protos";

// Профіль користувача для OutfitOfferService: готові множники за ключами ознак.
// Ключі: item:{guid}, color:{назва}, pattern:{int}, slot:{Top|Bottom|FullBody|Shoes|Outerwear|Accessory}.
// Відсутній ключ = 1.0. Значення вже обмежені діапазоном [Min, Max] з конфігурації сервісу.
service PersonalizationService {
  rpc GetProfile (GetProfileRequest) returns (GetProfileResponse);
}

message GetProfileRequest {
  string user_id = 1;
}

message GetProfileResponse {
  map<string, double> multipliers = 1;
  int32 try_events_count = 2;   // скільки «Спробую» враховано; для логів і діагностики
}
```

## Таблиці PersonalizationService (Postgres, окрема БД)

| Таблиця | Колонки (суттєві) | Примітки |
|---|---|---|
| `try_events` | `id`, `user_id`, `generation_id`, `chosen_outfit_key`, `chosen_position`, `scorer_version`, `shown` (jsonb: увесь знімок), `created_at` | унікальний `(user_id, generation_id, chosen_outfit_key)`; індекс `(user_id, created_at)` |
| `profile_features` | `user_id`, `feature_key`, `chosen_w`, `expected_w`, `rating_sum`, `rating_n`, `updated_at` | PK `(user_id, feature_key)`; лічильники з розпадом, множник рахується при читанні |
| `feedback_prompts` | `id`, `user_id`, `try_event_id`, `status` (`Pending`, `Shown`, `Dismissed`, `Answered`, `Expired`), `asked_count`, `created_at`, `shown_at`, `answered_at` | один prompt на одну подію «Спробую» |
| `feedback_responses` | `id`, `prompt_id` (унікальний), `user_id`, `rating`, `answered_at` | |
| `feedback_response_tags` | `response_id`, `tag_code` | |
| `feedback_tags` | `code`, `category`, `sort_order`, `is_active` | довідник, наповнюється сідером |
| `prompt_schedule` | `user_id` (PK), `next_allowed_at`, `dismiss_streak` | стан графіка показу |

Профіль зберігається як лічильники на пару «користувач × ознака», а не як один рядок: множники рахуються з них при читанні. Це один індексований запит на `user_id` (порядку сотні рядків), без окремого кроку перерахунку.

## Правила поп-апу

1. `GET prompt`: якщо `now < next_allowed_at` → `204`.
2. Беремо найновіший `Pending` prompt, події якого **не молодші за `MinDelayAfterTry`** (24 год: питати «як вийшло» одразу після кліку безглуздо) і **не старші за `PromptTtlDays`** (14 днів, старші стають `Expired`).
3. Показ: `status = Shown`, `asked_count++`, `next_allowed_at = now + інтервал(dismiss_streak)`, де інтервали `3 → 7 → 14` днів.
4. Якщо при наступному `GET` попередній prompt лишився `Shown`, це неявне закриття: `dismiss_streak++`.
5. `dismiss` рахується так само. Після `MaxAsksPerPrompt` (2) показів без відповіді prompt стає `Expired`.
6. `answer`: `dismiss_streak = 0`, `next_allowed_at = now + 3 дні`.
7. Один prompt на пару `(user_id, outfit_key)` у вікні `PromptTtlDays`, щоб не питати двічі про той самий образ.

## Як рахуються множники

Для користувача `u` і ознаки `f` (ключі: `item:`, `color:` для обох кольорів речі, `pattern:`, `slot:`):

- **Вибір.** `c_f` = кількість подій «Спробую», де вибраний образ містить `f`.
- **Очікування.** `e_f` = сума вагових часток `q_pos` по показаних образах, що містять `f`. Частки `q_pos` нормовані на набір так, що `Σ q = 1`. Це очікувана кількість виборів `f`, якби користувач вибирав лише за позицією.
- **Підйом.** `lift_f = (c_f + k) / (e_f + k)`, де `k` це початкова вага, що тримає `lift` біля 1.0 на малих даних.
- **Оцінки.** `r_f = Σ (rating − 3)/2 / (n_f + k_r)` по оцінених образах з `f`; значення в діапазоні `(−1, 1)`.
- **Множник.** `m_f = clamp( exp(γ · ln lift_f + ρ · r_f), Min, Max )`.
- **Розпад.** Усі суми множаться на `0.5^(Δt / HalfLifeDays)`.

Приклад (`k = 3`, `γ = 0.5`): користувач двічі обрав синє при очікуваних 0.75 → `lift = 5/3.75 ≈ 1.33`, `m ≈ 1.15`. Без даних `lift = 1`, `m = 1`.

Позиція враховується через `q_pos`, бо верхні образи і так обирають частіше. Без цього множники просто підсилювали б власні уподобання моделі. Залишковий ризик: персоналізація сама впливає на порядок показу. Його обмежують межі `Min`/`Max`.

**Множник образу в OfferService:** `ln m_outfit = Σ_g w_g · mean_{f ∈ g} ln m_f` по групах `g = item, color, pattern, slot`, і результат обмежується тим самим `[Min, Max]`. Потім `FinalScore = ModelScore × m_outfit`. Це відбувається **у beam search** через декоратор над `IOutfitScorer`, тому відсікання кандидатів уже бачить персоналізований скор. Бонус еталонів і штраф за повтор лишаються після нього.

Слот-ознаки майже постійні (верх, низ і взуття є в кожному образі), тож реально вони вчать: «любить верхній одяг» і «сукня замість верх+низ».

Віртуальні речі (Gap Analysis) не дають ключа `item:`, але дають `color:`, `pattern:`, `slot:`.

## Інтеграція в OutfitOfferService (фаза 3)

- gRPC-клієнт `PersonalizationProfileClient` з дедлайном 300 мс.
- `PersonalizedOutfitScorer`: декоратор над `NetworkOutfitScorer`. Профіль користувача передається через scoped-контекст, який орендує оркестратор перед генерацією (інтерфейс `IOutfitScorer` зараз про користувача не знає).
- `OutfitScore` отримує `PersonalMultiplier` (за замовчуванням 1.0). Базовий скор = `FinalScore / PersonalMultiplier`, і саме його сервіс логує в знімок для моніторингу.
- **Fallback:** якщо профіль недоступний або дедлайн вичерпано, генерація йде з нейтральними множниками і попередженням у `warnings` (як зараз для еталонів).

## Параметри (початкові значення, підбираються на даних)

| Параметр | Де | Початкове |
|---|---|---|
| `PopupIntervalsDays` | Personalization | `[3, 7, 14]` |
| `MinDelayAfterTry` | Personalization | 24 год |
| `PromptTtlDays` / `MaxAsksPerPrompt` | Personalization | 14 / 2 |
| `PositionWeights` (для `q_pos`) | Personalization | `[1.0, 0.7, 0.5, 0.4]`, далі 0.3 |
| `PriorK` / `RatingPriorK` | Personalization | 3 / 3 |
| `Gamma (γ)` / `RatingWeight (ρ)` | Personalization | 0.5 / 0.3 |
| `HalfLifeDays` | Personalization | 60 |
| `MinMultiplier` / `MaxMultiplier` | Personalization і OfferService | 0.7 / 1.3 |
| `GroupWeights (w_g)` | OfferService | item 1, color 1, pattern 1, slot 1 |
| `ProfileTimeoutMs` | OfferService | 300 |

## Початковий довідник тегів (`feedback_tags`)

| Код | Категорія | Що вказує |
|---|---|---|
| `colors_clash` | Scorer | кольори не поєднуються |
| `style_mismatch` | Scorer | речі різних стилів |
| `proportions_off` | Scorer | невдалі пропорції |
| `wrong_weather` | Filter | не для такої погоди |
| `wrong_occasion` | Filter | не для цього приводу |
| `item_misrecognized` | DataQuality | річ розпізнана неправильно |
| `too_boring` | Diversity | нудно |
| `repeated_items` | Diversity | одні й ті самі речі |
| `not_my_style` | Personal | не мій стиль |
| `uncomfortable` | Personal | незручно |
| `other` | Other | інше (без вільного тексту) |

У v1 теги лише зберігаються й дають звіти (куди дивитися: скорер, фільтри, дані). На множники вони не впливають.

## Фази реалізації

1. **Фаза 0.** Зміни відповіді `/offers/generate` (поля вище) і тест на детермінованість `outfitKey`.
2. **Фаза 1.** Каркас `PersonalizationService`: проєкт, БД, міграції, довідник тегів, `POST try`, ідемпотентність, маршрут у Gateway і docker-compose.
3. **Фаза 2.** Prompt: `GET prompt`, `answer`, `dismiss`, графік показу. Тести на правила.
4. **Фаза 3.** Профіль: лічильники, формули, `GetProfile`. Юніт-тести на формулу (холодний старт = 1.0, межі, розпад, поправка на позицію).
5. **Фаза 4.** Інтеграція в OfferService: клієнт, декоратор, fallback, `PersonalMultiplier`.
6. **Фаза 5.** Моніторинг: кореляція скору моделі й оцінок, розподіл тегів. Підбір параметрів.

Після кожної фази додається рядок у `CHANGELOG.md`.

## Відкриті питання

1. **Версія моделі.** `ScoreOutfitGrpcResponse` не містить версії. Пропоную поки брати з конфігу OfferService, а пізніше додати поле в proto Network (адитивно).
2. **Теги і множники.** У v1 теги не впливають. Чи хочете, щоб `not_my_style` уже зараз давав сильніший негатив на ознаки образу?
3. **Віртуальні речі в «Спробую».** Образи з віртуальними речами (Gap Analysis) можна «спробувати»? Пропоную в v1 так, але без ключа `item:` для віртуальних.
4. **Довіра до клієнта.** Знімок приходить із клієнта і його можна підробити. Допустимо до авторизації; потім або підпис відповіді генерації, або короткий кеш результату в OfferService.
5. **Мінімальна затримка** перед питанням (24 год) і `PromptTtlDays` (14) підібрані навмання.
