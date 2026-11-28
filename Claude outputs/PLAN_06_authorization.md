# План №6: авторизація для всіх сервісів

Статус (2026-11-28): реалізовано на гілці `feature/authorization` (від `dev` після мерджа PLAN_05), не закомічено. Рішення користувача: JWT перевіряють і Gateway, і кожен сервіс; `userId` береться з токена; внутрішні порти закриваємо від мережі; ключ підпису виноситься з репозиторію в `.env`.

## Модель

- **Токен** видає UserService (HS256): `nameid` це userId, роль у claim `http://schemas.microsoft.com/ws/2008/06/identity/claims/role` (один рядок, а якщо ролей кілька, то масив), `iss` = `Jwt:Authority`, `aud` = `Jwt:Audience`, живе 1 годину; refresh-токен 30 днів.
- **Ключ** `Jwt:SigningKey` один на Gateway, UserService, ShelfsService, OutfitOfferService і PersonalizationService. У репозиторії його немає: `Jwt__SigningKey` ← `JWT_SIGNING_KEY` з `backend/Microservices/.env`. Сервіс без ключа (або коротше за 32 символи) не стартує.
- **Шари.** Gateway (Ocelot `AuthenticationOptions`) відсікає запити без токена; кожен REST-сервіс сам перевіряє токен, ролі й власність, бо до сервісів можна дістатися й повз Gateway.
- **userId.** Береться з токена. Клієнт може й далі надсилати його в тілі чи query, але він мусить збігатися з токеном (інакше 403); адміністратор може діяти за іншого; порожній userId означає «я».
- **Внутрішні gRPC-виклики** (Wardrobe, Network, Image, Parse, GetProfile) не автентифікуються: їх захищає закрита мережа (порти опубліковані лише на `127.0.0.1`, а Network узагалі не опублікований).

## Матриця прав

| Сервіс / ендпоінт | Хто |
|---|---|
| UserService: `sign-in`, `refresh-token`, `add-user` | усі (реєстрація завжди дає роль `User`; ролі з запиту бере лише Admin) |
| UserService: `getById`, `update-user` | сам користувач або Admin (ролі, стан і підтвердження пошти міняє лише Admin) |
| UserService: `verify-user-password` | лише сам користувач |
| UserService: список користувачів, видалення, `get-roles` | Admin |
| ShelfsService: полиці й речі (створення, читання, зміна, перенесення, видалення) | власник або Admin; чужа річ чи полиця дає 404 |
| ShelfsService: `get-image`, `recognize` | будь-який користувач із токеном (фото не привʼязані до власника) |
| ShelfsService: `items/attributes` | усі (публічний довідник, його читає ParseImageService без токена) |
| ShelfsService: `embeddings/backfill` | Admin |
| OutfitOfferService: `generate`, `suggestions`, `get-weather` | користувач із токеном (`userId` з токена) |
| OutfitOfferService: `reference/*` | Designer або Admin |
| PersonalizationService: `try`, `prompt`, `tags` | користувач із токеном (`userId` з токена) |
| PersonalizationService: `prompt/{id}/shown, answer, dismiss` | лише власник prompt'а (чужий це 404, стан не змінюється) |
| PersonalizationService: `reports/summary`, `reports/replay` | Admin |

## Виправлено попутно (знайдено при перевірці)

- Анонімна реєстрація з `roles: ["Admin"]` видавала токен адміністратора (підтверджено наживо до виправлення).
- У `UserService` глобальний `Configurator` робив `AllowAnonymous` усім ендпоінтам одразу.
- `sign-in` після невдалої перевірки пароля відповідав 401, але далі видавав і зберігав токени; `refresh-token` з невідомим токеном падав у 500, а з протермінованим видавав нову пару після 401.
- У debug-логах були пароль і токени.
- Фронтенд читав ролі з claim `roles`, якого в токені немає, тож посилання «Designer» ніколи не показувалось.
- `MoveItem` звертався до відсутньої речі раніше за перевірку на null.

## Налаштування перед запуском

1. У `backend/Microservices/.env` додати `JWT_SIGNING_KEY=<випадковий рядок від 32 символів>` (команда генерації в `.env.example`, криптостійкий RNG). Без цього `docker compose` не стартує.
2. Перезібрати й перезапустити `gateway`, `userservice`, `shelfsservice`, `outfitofferservice`, `personalizationservice` і `webui` (`compose_build.bat`: `1 3 4 5 8 7`).
3. Вже видані токени стають недійсними, якщо ключ змінився: користувачам треба залогінитись знову.
4. Локальний запуск з Visual Studio бере ключ із `appsettings.Development.json` (dev-значення, не секрет).

## Відомі межі та пропозиції

- Фото в ImageService не привʼязані до власника: будь-який залогінений користувач, що знає ім'я файла, отримає фото (імена файлів непередбачувані, але це не контроль доступу).
- Внутрішній трафік gRPC без автентифікації: безпека тримається на закритих портах і docker-мережі. Для зовнішнього розгортання потрібен service-токен чи mTLS.
- Немає обмеження частоти спроб для `sign-in` і `add-user` (за Gateway всі клієнти мають одну IP-адресу, тож проста привʼязка до IP не годиться).
- Refresh-токени лежать у БД у відкритому вигляді (порівнюються без урахування регістру); краще зберігати хеш.
- Токен живе в `localStorage` на фронтенді (вразливий до XSS); альтернатива httpOnly-cookie.
- `Ocelot`: маршрут `/users/update-user` оголошений як `PUT`, а UserService і фронтенд використовують `POST`; це існуюча розбіжність, авторизація її не зачіпає.
- Корінь `/` Gateway повертає 404 (його перехоплює Ocelot), так було і до змін; діагностичні `/test/*` тепер лише для Admin.
