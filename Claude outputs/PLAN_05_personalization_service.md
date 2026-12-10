# План №5: PersonalizationService (фідбек, «Спробую», персональні множники)

Статус (2026-11-28): усі фази 0–5 реалізовані; лишилося розгорнути, зібрати дані й підібрати параметри. Контракт уточнено за результатами звірки з кодом (розділ нижче). UI свідомо поза планом.

## Зміни після звірки з кодом (2026-11-27)

Фаза 0 реалізована (див. CHANGELOG). Під час звірки з кодом знайдено розбіжності. Нижче правки, які **замінюють** відповідні місця плану; фази 1–4 робляться вже з ними.

1. **БД.** Окремої БД немає: усі сервіси живуть в одній `onlineShelf_db` у контейнері `onlineshelfdb`, кожен у своїй схемі (`user_service`, `outfit_offer_service`). PersonalizationService отримує схему `personalization_service` у тій самій БД, без нового контейнера Postgres.
2. **`outfitKey`.** Існуючий ключ у `DistinctBy` був не хешем, а рядком із `Guid.Order()`. Тепер це `OutfitKey.Compute` (ordinal-сортування рядків `Guid "D"`, SHA-256, 16 байт у hex), `DistinctBy` переведений на нього. PersonalizationService реалізує той самий алгоритм окремо (спільної бібліотеки між сервісами немає) і звіряється з еталонним вектором з `OutfitKeyTests`.
3. **`GET /personalization/prompt` не має змінювати стан.** Фронтенд на react-query перезапитує дані при фокусі й ремаунті. За правилами 1–3 другий `GET` отримав би `204`, і поп-ап зник би, а правило 4 порахувало б це неявним закриттям. Тому: `GET` лише читає і повертає той самий prompt, доки він `Shown` менше `PromptReshowWindow` (1 год) тому; факт показу фіксує окремий `POST /personalization/prompt/{id}/shown` (ідемпотентний): саме він ставить `Shown`, `asked_count++` і `next_allowed_at`.
4. **Базовий скор.** `FinalScore / PersonalMultiplier` дасть невірне число: після декоратора `BeamSearchOutfitGenerator.ApplyReferenceBonusAsync` ще множить `FinalScore` на бонус еталонів. `OutfitScore` отримує окреме поле `ModelScore` (сирий скор моделі), а в знімок і логи йде воно.
5. **`IOutfitScorer` використовує й Gap Analysis** (`GapSuggestionService`). `PersonalizedOutfitScorer` без профілю в контексті має бути прозорим (множник 1.0), інакше поради персоналізуються або падають. Прогрів (`OutfitGenerationWarmupService`) профіль не просить.
6. **gRPC-порт.** Gateway (Ocelot) проксує лише HTTP. Для `GetProfile` PersonalizationService відкриває окремий h2c-порт (за зразком ShelfsService: REST `8080`, gRPC `8082`), а в OfferService додається `GrpcSettings:PersonalizationServiceUrl`.
7. **Оцінки зміщені.** Оцінюються лише образи, які користувач сам обрав («Спробую»), тож середня оцінка > 3, а `slot:Top/Bottom/Shoes` є в кожному образі. Без поправки `r_f` майже однаково піднімає всі універсальні ознаки (це зсув користувача, а не смак). Тому в `r_f` використовується `rating − μ_u`, де `μ_u` це згладжене середнє оцінок користувача (prior 3.0 з вагою `RatingPriorK`).
8. **Нормалізація ознак.** Назви кольорів у нижньому регістрі (invariant), порожній `ColorSecond` ключа не дає. У середньому по групі `mean_{f∈g} ln m_f` усі ознаки образу беруть участь, а ознака без запису дає `ln m = 0`: нова річ нейтральна, а не ігнорується.
9. **Віртуальні речі (питання 3, рішення 2026-11-28: «Спробую» підтримується).** Віртуальні образи приходять з `/offers/suggestions`, а не з `/offers/generate`. Тому `/offers/suggestions` теж віддає `generationId`, `scorerVersion` і `outfitKey` образу, а речі несуть `itemId`, `colorMain`, `colorSecond`, `pattern`. `itemId` віртуальної речі це Id речі еталону (раніше `Guid.NewGuid()`), щоб ключ образу був стабільним. `POST try` приймає образи з `isVirtual = true`; у профілі (фаза 3) віртуальні речі не дають ключа `item:`, але дають `color:`, `pattern:`, `slot:`. Поради Gap Analysis не персоналізуються, тож `personalMultiplier` для них завжди 1.0 (поле в знімку необов'язкове).

### Статус фаз

- Фаза 0: **готово** (2026-11-27), плюс поля «Спробую» в `/offers/suggestions` (2026-11-28).
- Фаза 1: **готово** (2026-11-28): каркас, схема `personalization_service`, автоматичне створення схеми, міграції й сід тегів при старті (як у UserService, але в усіх середовищах і з очікуванням БД), `POST /personalization/try`, `GET /personalization/tags`, маршрут Gateway, docker-compose (порт `8084`). Перевірено на живому Postgres: старт, повторний старт, 12 паралельних однакових кліків дають одну подію.
- Фаза 2: **готово** (2026-11-28). Реалізовано з поправкою 3: `GET prompt` не змінює стан, показ підтверджує `POST .../shown`. Деталі, яких не було в початковому плані:
  - prompt створюється ліниво при першому `GET` після події «Спробую» (одна подія = один prompt), тож події, збережені у фазі 1, підхоплюються без бекфілу; правило «один prompt на образ» діє у вікні `PromptTtlDays` від часу події;
  - `GET` повертає той самий prompt `PromptReshowWindowMinutes` (60 хв) після підтвердженого показу, і лише після цього непідтверджений prompt вважається неявно закритим; `DismissStreak++` рахується в момент показу наступного prompt'а;
  - `dismiss` піднімає `DismissStreak`, але `next_allowed_at` не міняє (його вже виставив показ), тож явне й неявне закриття дають однаковий графік 3 → 7 → 14 днів;
  - prompt можна показати повторно, доки `AskedCount < MaxAsksPerPrompt`; закриття після останнього показу робить його `Expired`;
  - `dismiss` для непоказаного prompt'а і повторна відповідь дають `409`; невідомий id дає `404`; невідомі чи вимкнені коди тегів дають `400`;
  - `answer` скидає `DismissStreak` і ставить `next_allowed_at = now + PopupIntervalsDays[0]`.
- Фаза 3: **готово** (2026-11-28). Формули з розділу «Як рахуються множники» плюс правка 7 (оцінки центруються). Що саме реалізовано й відрізняється від чернетки:
  - лічильники в `profile_features` (`ChosenW`, `ExpectedW`, `RatingSum`, `RatingN`, `UpdatedAt`) і додаткова таблиця `user_profiles` (сума й кількість оцінок користувача для середнього μ_u, кількість врахованих «Спробую»); множник рахується при читанні, окремого перерахунку немає;
  - **ліниве достроювання**: події «Спробую» й відповіді мають прапор `ProfileApplied`, `GetProfile` спершу враховує ті, що ще з `false`, у транзакції з `pg_advisory_xact_lock` по користувачу (10 паралельних викликів дали рівно один облік); тим самим події з фаз 1–2 підхопились без бекфілу, а профіль перебудовується очищенням таблиць і скиданням прапорів (є тест);
  - ознаки образу рахуються за наявністю (два сині предмети це одне `color:blue`); віртуальна річ не дає `item:`; порожній другий колір ключа не дає;
  - `r_f = clamp((RatingSum − n·μ_u)/2 / (n + k_r), −1, 1)`, `μ_u` це згладжене до 3.0 середнє оцінок користувача;
  - у відповідь `GetProfile` потрапляють лише ключі з множником ≠ 1.0;
  - gRPC: `personalization.proto`, окремий h2c-порт `8082` поруч із REST `8080` (Kestrel у `appsettings.json`; у Development `5024` і `5025`). Клієнт OfferService (фаза 4) має брати цей самий proto з `GrpcServices="Client"` і адресу `http://personalizationservice:8082`.
  - Відома властивість: ознака, що є в усіх образах (напр. `pattern:0`, якщо все однотонне), теж отримує сигнал оцінки. Для ранжування це нешкідливо, бо множник спільний для всіх образів, але цифра `personalMultiplier` зсувається. Якщо заважатиме, ознаки без варіації можна виключати при читанні.
- Фаза 4: **готово** (2026-11-28). Реалізовано за планом і правками 4 та 5:
  - `PersonalizedOutfitScorer` обгортає `NetworkOutfitScorer` усередині beam search; `FinalScore = ModelScore × m_outfit`, `m_outfit = clamp(exp(Σ w_g · mean ln m_f), 0.7, 1.3)` (групи `item`, `color`, `pattern`, `slot`, ваги 1). Без профілю в контексті прозорий, тож Gap Analysis і прогрів не персоналізуються;
  - `OutfitScore.ModelScore` (сирий скор моделі) і `modelScore` у відповіді `/offers/generate`; опціональний `modelScore` у знімку «Спробую». `FinalScore / PersonalMultiplier` не використовується (див. правку 4);
  - клієнт `GrpcPersonalizationProfileProvider` з дедлайном `ProfileTimeoutMs = 300`; профіль запитується паралельно з погодою й гардеробом, тож дедлайн не додає затримки; профіль оренду має лише на час генерації;
  - fallback: будь-який збій профілю або вичерпаний дедлайн дає нейтральні множники й попередження `Personalization is unavailable; ...` у `warnings`; скасування запиту клієнтом пробрасується; `Personalization:Enabled = false` повністю вимикає запит;
  - підтверджено наскрізно на живому PersonalizationService: тепла відповідь `GetProfile` 6–20 мс, закритий порт дає помилку за ≈320 мс, порт, що мовчить, дає `DeadlineExceeded` за ≈320 мс;
  - у PersonalizationService профіль достроюється одразу після «Спробую» й відповіді (best-effort), а також прогрівається при старті, щоб перший `GetProfile` не впирався в дедлайн 300 мс.
- Фаза 5: **готово** (2026-11-28): інструменти моніторингу й підбору. Параметри за замовчуванням не змінювалися, бо реальних даних ще немає.
  - `GET /personalization/reports/summary?days=30`: покази «Спробую» за позицією вибраного образу (чи не вирішує все позиція) і за `scorerVersion`; частка відповідей на prompt; розподіл оцінок; теги й категорії тегів (Scorer, Filter, DataQuality, Diversity, Personal, Other) як частка відповідей з оцінкою 1–3; **кореляція скору моделі з оцінками** (Пірсон, Спірмен, середня оцінка по терцилях скору) загалом і по версіях скорера; середня оцінка за тим, чи множник підняв, знизив чи не змінив скор.
  - `GET /personalization/reports/replay?days=90&gammas=0,0.5,1&priorKs=1,3&halfLifeDays=60`: офлайн-підбір γ, `PriorK`, періоду напіврозпаду. Проквенційно програє «Спробую» кожного користувача й порівнює ранг вибраного образу за базовим скором із рангом із множником від профілю, побудованого лише з попередніх подій; віддає top-1 і MRR для кожної комбінації. Оцінки (ρ) у replay не беруть участі.
  - Обмеження: звіти читають до 5000 найновіших записів у пам'ять; для великих обсягів потрібна агрегація в БД. Ендпоінти поки без авторизації, як і решта.
- Таблиці додаються міграціями по фазах: у фазі 1 це `try_events` і `feedback_tags`; `feedback_prompts`, `feedback_responses`, `feedback_response_tags`, `prompt_schedule` додані у фазі 2, `profile_features` і `user_profiles` додані у фазі 3 (профіль при цьому добудовується з уже збережених знімків `try_events.Shown`). Колонки названі за конвенцією EF проєкту (PascalCase), а не snake_case з таблиці нижче; колонка знімка називається `Shown`.

## Рішення, ухвалені без узгодження (2026-11-28)

Користувач був відсутній, тож це мої рішення; кожне легко змінити.

1. Пункт 7 (віртуальні образи) зрозумів як «Спробую» підтримується і для `/offers/suggestions`.
2. Версія моделі (питання 1): `ScorerModelVersion` береться з конфігу OfferService, зараз `unversioned`. Її треба міняти вручну разом із заміною `.onnx`, інакше кореляція «по версіях» у звітах безглузда.
3. Теги (питання 2) на множники не впливають, `not_my_style` теж.
4. Довіра до клієнта (питання 4): знімок і `userId` приходять із клієнта, авторизації немає; усі ендпоінти `AllowAnonymous`, включно зі звітами.
5. 24 год і 14 днів (питання 5) лишені як в плані.
6. Таблиці й колонки названі за конвенцією EF проєкту (PascalCase), не snake_case із плану.
7. Prompt створюється ліниво при першому `GET`; `GET` не змінює стан, показ підтверджує `POST .../shown` (фронтенд мусить його викликати).
8. Ознака, що є в усіх образах, теж отримує сигнал оцінки (див. фазу 3).
9. Поради Gap Analysis не персоналізуються.
10. Fallback персоналізації: будь-який збій профілю дає нейтральні множники й попередження англійською в `warnings`.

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
