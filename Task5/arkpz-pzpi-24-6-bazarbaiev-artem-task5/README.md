# SmartScale • ЛР №5

Локальний демонстраційний стенд. До нього входять сервер ASP.NET Core 8, PostgreSQL, вебпанель і програмна модель двоопорних ваг. Для показу в браузері фізична плата не потрібна. Папка device також містить прошивку ESP32 та схему Wokwi з ЛР №4.

## Швидкий запуск у Windows з Docker Desktop

1. Розпакуй архів. Відкрий папку зі start.ps1 і compose.yaml. Запусти Docker Desktop у режимі Linux containers. Порт 5182 має бути вільним. Якщо сервер ЛР №3 досі працює, зупини його в терміналі через Ctrl+C.
2. Відкрий PowerShell у цій папці, переглянь start.ps1 та виконай:

~~~powershell
.\start.ps1
~~~

3. Під час першого запуску потрібен Інтернет для завантаження образів і пакетів. Сценарій створює локальний файл .env з випадковими ключами, запускає docker compose up --build -d і перевіряє API. Відкрий http://127.0.0.1:5182/ у звичайній вкладці браузера. Адреса Swagger — http://127.0.0.1:5182/swagger/index.html.
4. Для входу на вкладці «Керування» скопіюй лише значення ADMIN_KEY після знака рівності з .env. Не показуй файл на відео. Можна скопіювати ключ без його виведення:

~~~powershell
((Get-Content .env | Where-Object { $_ -like 'ADMIN_KEY=*' }) -split '=', 2)[1] | Set-Clipboard
~~~

Якщо локальна політика PowerShell не дозволяє запуск сценаріїв, створити .env та запустити Compose можна командами з вікна PowerShell:

~~~powershell
if (-not (Test-Path .env)) {
  'DB_PASSWORD','ADMIN_KEY','BACKUP_KEY' | ForEach-Object {
    $_ + '=' + [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
  } | Set-Content -Encoding ASCII .env
}
docker compose up --build -d
docker compose ps
~~~

Зупинка — docker compose down. Дані лишаються в томі scale_data. Не видаляй .env, бо там зберігаються паролі, потрібні для повторного підключення. Не публікуй його в GitHub. Для діагностики виконай docker compose logs --tail 40 api db.

## Локальне розгортання без контейнерів

Цей спосіб перевірено на Linux з .NET SDK 8.0.408, g++ і PostgreSQL 19. Налаштуй окрему порожню БД і передай чинний рядок підключення змінною ConnectionStrings__Scale. Приклад формату — Host=127.0.0.1;Port=5432;Database=smartscale_lab5;Username=postgres;Password=YOUR_PASSWORD. Власнику БД потрібен дозвіл на створення таблиць.

~~~bash
read -rsp 'PostgreSQL connection string: ' ConnectionStrings__Scale
export ConnectionStrings__Scale
export ScaleLab=1
export ScaleAdminKey=$(openssl rand -hex 32)
export ScaleBackupKey=$(openssl rand -hex 32)
dotnet publish server -c Release -o ./publish
g++ -std=c++14 -O2 device/bench.cpp -o ./publish/scale
cd publish
dotnet SmartScale.dll --urls http://127.0.0.1:5182
~~~

Для Windows без Docker потрібні .NET 8 SDK, PostgreSQL і g++ з MinGW-w64 у PATH. Відкрий PowerShell, за потреби зміни порт і користувача. Під час першого запуску для створення БД потрібен відповідний дозвіл.

~~~powershell
$pw = Read-Host "Пароль postgres" -AsSecureString
$plain = [System.Net.NetworkCredential]::new("", $pw).Password.Replace('"','""')
$env:ConnectionStrings__Scale = 'Host=127.0.0.1;Port=5432;Database=smartscale_lab5;Username=postgres;Password="' + $plain + '"'
Remove-Variable plain
$env:ScaleLab = "1"
$env:ScaleAdminKey = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
$env:ScaleBackupKey = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
dotnet publish server -c Release -o ./publish
g++ -std=c++14 -O2 -static device/bench.cpp -o ./publish/scale.exe
Set-Location publish
$env:ScaleAdminKey | Set-Clipboard
dotnet SmartScale.dll --urls http://127.0.0.1:5182
~~~

Адміністративний ключ уже в буфері обміну. Не закривай консоль під час показу. Після завершення натисни Ctrl+C. Для резервного копіювання застосовуються команди dotnet SmartScale.dll backup archive.ssb і dotnet SmartScale.dll restore archive.ssb з ЛР №3. Перед створенням постійної копії збережи ScaleBackupKey у менеджері паролів. Для відновлення використовуй порожню БД та той самий ключ.

## Перевірка під час захисту

- Перший запуск вкладки створює навчальний профіль, ваги й дев’ять синтетичних вимірювань за вісім дат. При оновленні сторінки профіль зберігається в sessionStorage. В іншій новій вкладці без цього сховища буде створено інший профіль. Після перезапуску з новою БД відкрий новий приватний сеанс.
- В «Огляді» перевір 72,70 кг, ІМТ 22,22 і зміну −0,10 кг/добу. Зміни ціль з 71 на 75 кг, онови прогноз і поверни 71 кг. Дати генеруються відносно дня запуску за UTC.
- У «Керуванні» задай горизонт 5 діб замість 90. Перевір, що в огляді прогноз зник. Віднови 90 діб. Вимкни ваги та виконай вимірювання, перевір відмову 404. Увімкни ваги.
- На вкладці «Ваги» введи 36 та 36 кг, поріг 0,20 кг, стрибок 0,30 кг. Після відмови зміни поріг на 0,10, стрибок на 0, одиниці на lb. Отримаєш 158,73 фунта. Поверни kg і знову натисни «Виміряти».
- Надішли запис, потім повтори його. Очікуй 201 і 200 та лише один запис із цим ID. В історії має бути десять записів. Після зміни налаштувань потрібно виконати нове вимірювання.
- Перевірка з другого термінала в каталозі проєкту — python smoke.py або py -3 smoke.py. Потрібен Python 3. Скрипт використовує стандартну бібліотеку й створює окремий тестовий профіль.

## Як відбувається вимірювання

Вебпанель відкриває сеанс через API, потім викликає /api/lab/sample. Процес device/bench.cpp відтворює десять пар відліків та використовує оригінальні Settings, Filter і Outbox з device/SmartScale/ScaleCore.h. Пакет повертається в браузер і після підтвердження надходить на POST /api/readings. Дані записуються через Entity Framework Core у PostgreSQL. При зміні одиниць на фунти пакет передає масу в кг.

Окремий варіант із Wokwi — запусти схему ЛР №4, виконай python device/bridge.py, скопіюй ARM у монітор, після стабілізації натисни SAVE. Скопіюй JSON назад, а ACK — до монітора. Цей скрипт створює інший профіль, тому результат перевіряй у терміналі. У відео використано програмний стенд з C++, без фізичної плати й без підключення Wokwi.

## Межі використання

Прототип призначено для синтетичних даних на локальній машині. ScaleLab=1 відкриває створення навчальних профілів і запуск обмеженого обчислювача C++. Не відкривай сервіс у публічній мережі. Docker Compose пройшов перевірку конфігурації. Фактичний запуск перевірено без контейнерів на Linux. Windows-команди наведено для відтворення.

Відео доступне окремим файлом. Підписи, план озвучення й часові позначки містяться в супровідних файлах поза Task5. Відео без голосу. Додай власне усне пояснення. Для YouTube вкажи українську мову відео і субтитрів. Перевір фактичні часові позначки після монтажу. За методичкою на GitHub можна розміщувати лише власний програмний код. Цей проєкт є навчальним прикладом.
