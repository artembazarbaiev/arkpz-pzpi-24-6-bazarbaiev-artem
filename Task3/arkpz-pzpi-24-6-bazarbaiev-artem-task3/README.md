# SmartScale • ЛР №3

Самостійна копія сервера, яка включає операції ЛР №2. Для ЛР №3 використовуй окрему БД. EnsureCreated не оновлює структуру старих таблиць. Робота з тестовими даними на локальному комп’ютері. Програмний клієнт для демонстрації — Swagger UI.

## Запуск у Windows

Потрібні .NET 8 SDK, запущений PostgreSQL, доступ до NuGet та Python 3.10+ для перевірки. Відкрий PowerShell у каталозі зі SmartScale.csproj. Введи команди по черзі. Для іншого порту або користувача зміни значення в $base. Роль повинна мати право створювати БД.

~~~powershell
dotnet restore
dotnet build
$pw = Read-Host "Пароль postgres" -AsSecureString
$plain = [System.Net.NetworkCredential]::new("", $pw).Password.Replace('"','""')
$base = 'Host=127.0.0.1;Port=5432;Username=postgres;Password="' + $plain + '";Database='
Remove-Variable plain
$tag = Get-Date -Format yyyyMMddHHmmss
$env:ConnectionStrings__Scale = $base + "lab3_$tag"
$env:ScaleRestoreConnection = $base + "copy3_$tag"
$env:ScaleAdminKey = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
$env:ScaleBackupKey = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
$dll = "bin/Debug/net8.0/SmartScale.dll"
~~~

Ключі зберігаються у поточному сеансі PowerShell. Якщо створюєш постійну копію, збережи ScaleBackupKey окремо в менеджері паролів. Без нього архів неможливо відновити. Не публікуй ключі й рядки підключення.

## Автоматична перевірка

Закрий інші програми на порту 5182. Після попередніх команд виконай:

~~~powershell
py -3 verify.py
~~~

Якщо немає py, використай python verify.py. Сценарій запускає та зупиняє сервер самостійно, створює навчальні записи, перевіряє відмову при відновленні в непорожню БД і відновлює дані в другу порожню БД. Для нового проходу вибери дві нові БД. У кінці має з’явитися PASS: 19 baseline + 28 additional HTTP requests; backup/restore OK. Журнал контрольного запуску — test-results.txt. Тести використовують стандартну бібліотеку Python. Запускай без параметра -O.

## Ручна демонстрація у Swagger

У тому самому вікні після перевірки або замість неї виконай:

~~~powershell
$env:ConnectionStrings__Scale = $base + "demo3_$tag"
dotnet $dll demo
$env:ScaleAdminKey | Set-Clipboard
dotnet $dll --urls http://127.0.0.1:5182
~~~

Збережи показаний DEMO_KEY локально. Адміністративний ключ уже в буфері обміну. Відкрий http://127.0.0.1:5182/swagger/index.html і вибирай **Try it out → Execute**. Для X-Key потрібне лише значення після DEMO_KEY=. Для X-Admin використовуй адміністративний ключ. Не показуй на відео реальні ключі. Для демонстрації згенеруй одноразові.

## Сценарій відео (скоригуй час за фактичним записом)

- 00:00 Покажи призначення проєкту, Statistics.cs, Admin.cs та таблиці Policies і Events.
- 00:45 GET /api/analysis з X-Key, heightM=1.8, targetKg=71, zone=UTC, unit=kg, lang=uk. Для восьми днів з дев’ятьма вимірами очікуються 72,7 кг, ІМТ 22,22, зміна −0,1 кг на добу і прогноз через 10 днів від дати створення набору. Створи набір у день показу.
- 02:00 Введи targetKg=75, поясни відсутність прогнозу. Поверни 71. Перемкни unit=lb, lang=en. Зріст і ціль на вході завжди в метрах та кілограмах.
- 02:45 GET /api/admin/accounts з ключем користувача в X-Admin дає 401. Підстав адміністративний ключ, знайди id профілю Demo. PUT /api/admin/accounts/{id}?blocked=true. Перевір відмову 401 в аналізі. Розблокуй через false.
- 04:00 GET /api/admin/settings повертає JSON. Збережи його. Виконай PUT з {"minDays":7,"horizon":5}. Прогноз через 10 днів зникає. Імпортуй початкові значення {"minDays":7,"horizon":90} через PUT. Перевір результат.
- 05:10 GET /api/admin/scales → PUT /api/admin/scales/{id}?disabled=true. Покажи, що POST /api/scales/{scaleId}/sessions відхилено. Увімкни пристрій через false. Покажи GET /api/admin/events.
- 06:10 Зупини сервер комбінацією Ctrl+C. Створи резервну копію і віднови її у новій БД за інструкцією нижче. Покажи ту саму статистику й запис restore у журналі.
- 07:30 Підсумуй результати. Для YouTube вкажи українську мову відео та субтитрів, додай фактичні часові позначки.

## Резервування та імпорт

~~~powershell
$file = Join-Path $env:TEMP "scale-$tag.ssb"
dotnet $dll backup $file
$env:ConnectionStrings__Scale = $base + "restored3_$tag"
dotnet $dll restore $file
dotnet $dll --urls http://127.0.0.1:5182
~~~

Це логічна копія семи таблиць разом з налаштуваннями. Вона не охоплює ролі PostgreSQL, сертифікати та змінні середовища. Файл створюється лише за новим шляхом. Відновлення виконуй без інших підключених клієнтів. Копія формується в пам’яті й розрахована на навчальний обсяг даних.

## Сертифікати

За замовчуванням приклад слухає лише локальну HTTP-адресу. GET /api/admin/certificate повертає 204 без налаштованого PFX. Щоб використати наявний сертифікат для localhost, перед запуском у PowerShell задай $env:Kestrel__Certificates__Default__Path абсолютним шляхом до PFX, а $env:Kestrel__Certificates__Default__Password — паролем до нього. Запусти dotnet $dll --urls https://localhost:7182 і перевір відбиток і дату завершення дії через Swagger на тій самій адресі. Для заміни зміни шлях і пароль, перезапусти сервер і звір відбиток. Це ручна операція. Для стандартного тесту використовуй сеанс без цих змінних.

## Межі прикладу

Сервер повертає повідомлення аналізу українською та англійською, а дати в API — у форматі ISO. Окремого вебінтерфейсу немає. Вхід через ключі призначений для локальної лабораторної. Не розгортай цей прототип публічно. Методичка передбачає власну реалізацію студента. Використовуй код як навчальний приклад. Для GitHub у папці Task3 не зберігай bin, obj, архіви баз, ключі та сертифікати.
