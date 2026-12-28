# SmartScale · ЛР №2

Локальний прототип на .NET 8 і PostgreSQL. Працюй із тестовими даними.
Для запуску потрібні .NET 8 SDK, запущений PostgreSQL та доступ до NuGet під час першого відновлення пакетів.
Відкрий PowerShell у папці, де лежить SmartScale.csproj.

```powershell
dotnet restore
dotnet build
$pw = Read-Host "Пароль локального користувача postgres" -AsSecureString
$plain = [System.Net.NetworkCredential]::new("", $pw).Password.Replace('"','""')
$env:ConnectionStrings__Scale = 'Host=127.0.0.1;Port=5432;Database=smartscale_lab2;Username=postgres;Password="' + $plain + '"'
Remove-Variable plain
dotnet run --no-build --urls http://127.0.0.1:5182
```

Якщо порт або обліковий запис відрізняються, зміни їх у рядку підключення. Використовуй окрему порожню БД. EnsureCreated створює БД за наявності прав і таблиці на першому запуску. schema.sql є альтернативою для ручного створення таблиць у порожній БД. Повторно його виконувати не потрібно. Коли модель змінюється, EnsureCreated не оновлює наявні таблиці.

Відкрий http://127.0.0.1:5182/swagger/index.html і вибирай Try it out → Execute. Схема доступна за /swagger/v1/swagger.json та у файлі openapi.json. У локальному прототипі X-Key містить сам ключ без префікса. Не публікуй сервер в Інтернеті. Для зовнішнього доступу потрібні HTTPS та повноцінне керування обліковими даними. Не показуй ключі справжніх користувачів на відео.

## Перевірка

У другому терміналі в цій папці запусти Python 3 командою py -3 test.py або python test.py. Сторонні модулі не потрібні. Очікується PASS 19. Кожний запуск створює два нові тестові профілі, ваги та сеанси, а тестове вимірювання наприкінці видаляє. test-results.txt містить журнал контрольного запуску. Команди зупинки у першому терміналі — Ctrl+C, потім Remove-Item Env:ConnectionStrings__Scale.

## План демонстрації у Swagger та pgAdmin (8 хв)

00:00 Покажи призначення SmartScale, файли Program.cs, Data.cs і зв’язки таблиць.
00:50 Відкрий Swagger, виконай POST /api/accounts з {"name":"Anna"}. Збережи id і key локально. Створи другий профіль Max.
01:40 Виконай POST /api/scales з ключем Анни у X-Key та {"name":"Home"}. Збережи id ваг і окремий ключ пристрою.
02:25 Виконай POST /api/scales/{scaleId}/sessions з ключем Анни. Скопіюй id сеансу і startedUtc. Для приладу в цій лабораторній ці значення вручну передаються через Swagger.
03:10 Виконай POST /api/readings з ключем ваг. Для id створи новий UUID командою [guid]::NewGuid() у PowerShell. Заміни значення в прикладі.

    {"id":"UUID запису","weighingId":"UUID сеансу","kg":72.4,"takenUtc":"значення startedUtc з Z"}

04:10 Повтори той самий запит (200), зміни kg на 73 (409) та на -1 (400). Відкрий pgAdmin, вибери smartscale_lab2 → Query Tool. Виконай запит:

    SELECT s."AccountId", r."Id", r."Kg", r."TakenUtc"
    FROM "Readings" r JOIN "Sessions" s ON s."Id" = r."WeighingId"
    ORDER BY r."TakenUtc" DESC;

05:15 Додай Макса через PUT /api/scales/{scaleId}/members/{accountId} з ключем Анни. Покажи GET /api/readings спочатку для Анни, потім для Макса. Спроба видалити запис Анни ключем Макса дасть 404.
06:25 Видали запис ключем Анни, повтори SELECT та запусти test.py. Поясни, як індекс і зовнішні ключі забезпечують цілісність.
07:30 Підсумуй перевірені функції. Аналітика, адміністрування та прошивка ESP32 належать до наступних робіт.

## Перед здачею

Згідно з методичкою, відео завантажують на YouTube облікового запису nure.ua з українською мовою відео та субтитрів, а часові позначки коригують за фактичним записом. У GitHub дозволено лише самостійно реалізований код. Використовуй цей проєкт як навчальний приклад. Не додавай bin, obj, паролі або сторонні бібліотеки.
