namespace RoManager.App.Localization;

/**
 * Changelog data from frontend/src/changelog.ts (2.1.0).
 * Shown from the version button in the status bar.
 */
public sealed record ChangelogEntry(
    string Version,
    string DateRu,
    string DateEn,
    string[] ChangesRu,
    string[] ChangesEn);

public static class ChangelogData
{
    public static readonly ChangelogEntry[] Entries =
    {
        new("0.08", "25 декабря 2026", "December 25, 2026",
            new[]
            {
                "В настройках убран устаревший блок «Столбцы таблицы»: таблица аккаунтов теперь всегда имеет компактный фиксированный вид.",
                "Добавлены горячие клавиши: Ctrl+F — поиск, Ctrl+, — настройки, F5 — обновить данные, Esc — снять выделение или очистить поиск, стрелки — перемещение по списку, Space — переключить выделение, Ctrl+A — выделить все, Enter — запуск или подключение, Ctrl+D — избранное, Delete — удалить или отвязать.",
                "Подсказки к поиску, кнопкам обновления, удаления и настроек показывают назначенные им сочетания клавиш.",
                "Исправлена опечатка в истории обновлений 0.06.",
                "Версия обновлена до 0.08.",
            },
            new[]
            {
                "Removed the outdated Table columns block from Settings: the account table now always keeps its compact fixed layout.",
                "Added keyboard shortcuts: Ctrl+F search, Ctrl+, settings, F5 refresh data, Esc clear selection or search, arrows move through the list, Space toggles the row, Ctrl+A selects all, Enter launches or connects, Ctrl+D toggles favourite, Delete removes or unbinds.",
                "Tooltips for search, refresh, delete and settings now show their shortcut keys.",
                "Fixed a typo in the 0.06 changelog.",
                "Version bumped to 0.08.",
            }),
        new("0.07", "12 декабря 2026", "December 12, 2026",
            new[]
            {
                "Список аккаунтов стал компактнее: в таблице остались чекбокс, аватар, имя и избранное, а остальные данные переехали в карточку «Информация об аккаунте» справа.",
                "Карточка сведений растягивается по высоте списка, длинные значения прокручиваются внутри неё и сбрасываются наверх при смене аккаунта.",
                "В режиме игры список аккаунтов приведён к тому же формату, а «Подключиться к игре» стала иконкой рядом с «Добавить».",
                "У выбранного аккаунта игры появилась такая же карточка с подробностями.",
                "Пометки в настройках собраны в контейнер: каждая — мини-блок с кнопкой удаления, они переносятся по строкам и прокручиваются, не удлиняя страницу.",
                "Поле ввода пометки и кнопка «Добавить» выровнены по высоте.",
                "Версия обновлена до 0.07.",
            },
            new[]
            {
                "The account list is more compact: the table keeps only the checkbox, avatar, username and favourite; the rest moved to the Account details card on the right.",
                "The details card stretches to the height of the list, long values scroll inside it, and its scroll resets when the selection changes.",
                "In games mode the account list uses the same compact format, and Connect to game is now an icon next to Add.",
                "The selected game account gets the same details card.",
                "Settings labels now live in one container: each is a mini-block with a delete button, wraps across rows and scrolls without stretching the page.",
                "The label input and the Add button are aligned by height.",
                "Version bumped to 0.07.",
            }),
        new("0.06", "8 декабря 2026", "December 8, 2026",
            new[]
            {
                "У каждого аккаунта появилась своя ссылка на приватный сервер: в панели игры кнопка «Подключить» открывает сервер по этой ссылке.",
                "Колонки «Аватар» и «Статус» больше не сжимают текст: иконки заменены векторными значками, сортировка осталась кликабельной.",
                "Аккаунты можно помечать: правый клик по строке добавляет метку, поиск и фильтр по меткам работают с ними же.",
                "В списке аккаунтов появилась собственная колонка пометок: до двух чипов и счётчик «+N», вся подсказка — по наведению.",
                "Фильтры по игре и по меткам объединены в одну карточку и могут применяться вместе.",
                "Ручки изменения ширины столбцов теперь фиксируют только сам столбец и хранят его в пикселях.",
                "История обновлений переработана: версия крупнее, рядом — дата, изменения чуть крупнее и читаемее.",
                "Версия обновлена до 0.06.",
            },
            new[]
            {
                "Every account now has its own private server link: the game panel's connect button opens that server.",
                "The avatar and status columns no longer squeeze text: vector icons replace the labels, sorting stays tappable.",
                "Accounts can be tagged: right-click a row to add a label, and search and filters work with them.",
                "The account list gained a dedicated labels column: up to two chips and a \"+N\" counter, full list on hover.",
                "Game and label filters now live in one card and can be combined.",
                "Column resize grips now move only the dragged column and are stored in pixels.",
                "The changelog has been redesigned: bigger version, date next to it, slightly larger update lines.",
                "Version bumped to 0.06.",
            }),
        new("0.05", "2 декабря 2026", "December 2, 2026",
            new[]
            {
                "«Режим игр»: полка с обложками, привязанными аккаунтами и быстрым запуском.",
                "Игру можно добавить по ID или ссылке на плейс — название, иконка и баннер подтягиваются автоматически.",
                "У каждой игры короткий тег из 4 символов со своим цветом: теги видны на полке и в списке аккаунтов.",
                "В списке аккаунтов появился счётчик привязанных игр с подсказкой по тегам и фильтр по одной или нескольким играм.",
                "Настройки перегруппированы: «Разное» отвечает за кастомизацию интерфейса, «Общие» — за сессию, аккаунты и «О приложении»; вкладка «Разработчик» убрана.",
                "Версия обновлена до 0.05.",
            },
            new[]
            {
                "Games mode: a shelf of game cards with artwork, bound accounts and quick launch.",
                "Add a game by place ID or link — the name, icon and banner are fetched automatically.",
                "Every game gets a short four-character tag with its own colour, shown on the shelf and in the account list.",
                "The account list shows a compact counter of bound games with a tag tooltip and a filter by one or more games.",
                "Settings are regrouped: Miscellaneous holds interface customisation, General holds the session, accounts and About; the Developer tab is gone.",
                "Version bumped to 0.05.",
            }),
        new("0.04", "29 ноября 2026", "November 29, 2026",
            new[]
            {
                "Появилось обновление прямо из программы: в настройках, раздел «О приложении», нажмите «Проверить обновления», а затем «Обновить».",
                "Архив скачивается с GitHub, проверяется по SHA-256 из sha256sums.txt и распаковывается на место старой версии. Приложение перезапускается само.",
                "Данные аккаунтов, ключевой файл, сохранённая сессия и настройки интерфейса при обновлении не перезаписываются.",
                "Столбцы таблицы «Статус», «Последний запуск» и «Данные» можно скрыть в настройках и вернуть в любой момент.",
                "Версия обновлена до 0.04.",
            },
            new[]
            {
                "The app can now update itself: in Settings, About, press Check for updates and then Update.",
                "The archive is downloaded from GitHub, verified against the SHA-256 in sha256sums.txt and unpacked over the old version. The app restarts by itself.",
                "Account data, the key file, the saved session and interface settings are never overwritten by an update.",
                "The Status, Last launch and Data table columns can be hidden in Settings and restored at any time.",
                "Version bumped to 0.04.",
            }),
        new("0.03", "25 ноября 2026", "November 25, 2026",
            new[]
            {
                "Исправлены «двойные» полупрозрачные панели: при кликах и изменении размера окна фон больше не дублируется и не становится непрозрачным.",
                "Размытие фона теперь настраивается: ползунок от 0 (резкий фон) до 36 (максимальное размытие) в настройках, раздел «Фон».",
                "Акцентный цвет интерфейса можно изменить: кнопки, выделение и активные элементы перекрашиваются без перезапуска. Настройка находится в «Интерфейсе».",
                "Заголовки, кнопки и вкладки набраны шрифтом Unbounded — он поддерживает кириллицу и латиницу. Текст таблицы остался системным шрифтом для читаемости.",
                "Версия обновлена до 0.03.",
            },
            new[]
            {
                "Fixed the doubled translucent panels: clicking or resizing the window no longer duplicates the background or leaves opaque copies.",
                "Background blur is now adjustable: a slider from 0 (sharp) to 36 (strongest blur) in Settings → Background.",
                "The interface accent colour can be changed: buttons, selection and active elements recolour without a restart. The setting lives in Interface.",
                "Headings, buttons and tabs use the Unbounded typeface, which includes Cyrillic and Latin. Table text stays on the system font for readability.",
                "Version bumped to 0.03.",
            }),
        new("0.02", "20 ноября 2026", "November 20, 2026",
            new[]
            {
                "Появилось сохранение сессии менеджера: ключевой файл .json и код авторизации (фраза и PIN) хранятся в manager-session.json, и следующий запуск открывает хранилище автоматически.",
                "В настройках можно отключить сохранение сессии, задать срок хранения в днях и забыть сохранённые данные. Секреты шифруются для текущего пользователя Windows (DPAPI).",
                "У аккаунтов появилось избранное: звезда в последнем столбце, а избранные строки подсвечиваются золотом.",
                "Избранные аккаунты поднимаются в начало списка.",
                "Таблица сортируется по столбцам: имя, статус, последний запуск и данные; повторный клик меняет направление.",
                "Добавлен поиск по имени аккаунта.",
                "Заголовки столбцов выровнены со строками таблицы.",
                "Вход в Roblox снова выполняется во встроенном окне браузера: после входа cookie сразу попадает в менеджер, отдельный Edge/Chrome не открывается.",
                "Удаление аккаунтов подтверждается в отдельном окне, как и добавление.",
                "Версия в интерфейсе записывается так же, как тег релиза: 0.02. В архив больше не попадают лишние папки локализаций и неиспользуемые компоненты Windows App SDK — сборка стала компактнее и понятнее.",
            },
            new[]
            {
                "The manager can now remember the session: the key .json file and the sign-in code (phrase and PIN) are stored in manager-session.json, so the next launch unlocks the vault automatically.",
                "Settings let you turn session saving off, choose how many days to keep it and forget the saved data. Secrets are encrypted for the current Windows user (DPAPI).",
                "Accounts now have favourites: a star in the last column, with favourite rows highlighted in gold.",
                "Favourite accounts are moved to the top of the list.",
                "The table can be sorted by column: name, status, last launch and data; click again to reverse the order.",
                "Added a search box for account names.",
                "Column headers are now aligned with the table rows.",
                "Roblox sign-in uses an embedded browser window again, so the cookie reaches the manager right after login without opening a separate Edge/Chrome window.",
                "Account deletion is confirmed in its own window, like adding an account.",
                "The version in the UI now matches the release tag (0.02). The archive no longer ships unused localization folders or Windows App SDK components, so the portable folder is smaller and easier to read.",
            }),
        new("0.01", "18 ноября 2026", "November 18, 2026",
            new[]
            {
                "Приложение переписано с WebView2 + React на C# и WinUI 3: тот же интерфейс, но нативная отрисовка.",
                "Сохранён весь функционал 2.1.0: вход по ключевому файлу, аккаунты, запуск игры, настройки и история обновлений.",
                "Матовое стекло с настоящим размытием фона и прозрачная нижняя панель статуса.",
                "Цвета волн фона выбираются через встроенную палитру; шейдер стал заметно легче для процессора.",
                "Анимированный фон теперь считает видеокарта: тот же GLSL-визуал портирован в HLSL и идёт через Win2D, нагрузка на процессор упала примерно в тридцать раз.",
                "При проблемах с драйвером или в RDP фон автоматически откатывается на CPU-версию (shader.json: renderer).",
                "Переключение языка перенесено в настройки, а настройки открываются одной кнопкой в шапке.",
                "Исправлен выбор ключевого файла при авторизации.",
                "Кнопки управления аккаунтом стали выдвижными «шторками» с плавным раскрытием и полем ввода со стрелкой.",
                "Строка под курсором подсвечивается мягкой серой волной, как выделение выбранного аккаунта.",
                "Шторки управления аккаунтом плавно сворачиваются при сбросе выбора, а не рывком.",
                "В «О программе» появились описание, ссылка на GitHub, версия, лицензия MIT, папка данных и проверка обновлений.",
                "Переключатель языка и тексты настроек обновляются сразу, без повторного открытия окна.",
                "Добавление аккаунта открывается отдельным окном, а не слоем поверх дашборда.",
                "Окно добавления аккаунта отделено от блока cookie линией с подписью «ИЛИ», а окна добавления и настроек закрываются вместе с главным окном.",
            },
            new[]
            {
                "The app has been rewritten from WebView2 + React to C# and WinUI 3: same interface, native rendering.",
                "All 2.1.0 features are preserved: key-file sign-in, accounts, game launch, settings and changelog.",
                "Frosted glass with real background blur and a transparent status bar.",
                "Wave colours are picked with a built-in colour picker; the shader is much lighter on the CPU.",
                "The animated background is now rendered by the GPU: the same GLSL look ported to HLSL and drawn with Win2D, cutting CPU load roughly thirty-fold.",
                "If a driver fails or the app runs over RDP, the background falls back to the CPU renderer (shader.json: renderer).",
                "The language switch now lives in settings, and settings open from a single header button.",
                "Fixed key-file selection during sign-in.",
                "Account management buttons are now sliding drawers with a smooth reveal and an input with an arrow button.",
                "The row under the cursor gets a soft grey wave highlight, matching the selected-account highlight.",
                "Account drawers now collapse smoothly when the selection is cleared instead of snapping back.",
                "The About section now shows a description, GitHub link, version, MIT licence, data folder and an update check.",
                "The language switch and settings texts update immediately, without reopening the window.",
                "Adding an account now opens in its own window instead of a layer over the dashboard.",
                "The browser button and the cookie block are split by an \"OR\" divider, and the add-account and settings windows now close together with the main window.",
            }),
        new("pre-0.02", "13 ноября 2026", "November 13, 2026",
            new[]
            {
                "Главное окно и окно настроек получили нативную рамку Windows: системный заголовок, кнопки и плавный ресайз.",
                "Интерфейс адаптируется под размер окна: dashboard перестраивается в одну колонку, таблица и нижняя панель подстраиваются.",
                "Уведомления, ошибки и информация выводятся плашкой в верхней части окна: действия в ряд и кнопка закрытия.",
                "В нижней панели появилась кнопка версии — по клику открывается это окно с историей обновлений.",
                "История обновлений доступна на русском и английском (переключатель RU/EN), пункты отмечены прочерками.",
                "Новые хранилища шифруются AES-256-GCM (PBKDF2-SHA256, 600 000 итераций). Старые хранилища открываются и сохраняются в прежнем формате.",
                "Multi Roblox, автообновление cookie, встроенный Chrome и выключение анимированного фона в настройках.",
                "Усилена защита WebView2: в релизе отключены DevTools и внешняя навигация, добавлены CSP и защита от path traversal.",
                "Портативная сборка win-x64 с контрольной суммой SHA-256, CI и релизный workflow.",
            },
            new[]
            {
                "The main window and the settings window now use the native Windows frame: system title bar, window buttons and smooth resizing.",
                "The layout adapts to any window size: the dashboard collapses to a single column and the table and status bar adjust.",
                "Notifications, errors and information appear as banners at the top of the window with inline actions and a close button.",
                "A version button in the bottom bar opens this changelog window.",
                "The changelog is available in Russian and English (RU/EN switch) and uses dashes instead of coloured bullets.",
                "New vaults are encrypted with AES-256-GCM (PBKDF2-SHA256, 600,000 iterations). Legacy vaults open and stay in the old format.",
                "Multi Roblox, automatic cookie refresh, bundled Chrome and an animated background toggle in settings.",
                "Hardened WebView2: DevTools and external navigation disabled in release builds, CSP and path traversal protection added.",
                "Portable win-x64 build with SHA-256 checksums, CI and a release workflow.",
            }),
        new("pre-0.01", "7 ноября 2026", "November 7, 2026",
            new[]
            {
                "Новый интерфейс на React + TypeScript (Vite) по исходному макету.",
                "Матовое стекло, анимированный GLSL-фон с тремя цветами и регулировкой скорости.",
                "Безрамочное окно с ресайзом за края и отдельное окно настроек.",
                "Приватный режим логов и ротация лога.",
            },
            new[]
            {
                "New React + TypeScript (Vite) interface based on the original design.",
                "Frosted glass, an animated GLSL background with three colours and speed control.",
                "Borderless window with edge resizing and a separate settings window.",
                "Private log mode and log rotation.",
            }),
    };
}
