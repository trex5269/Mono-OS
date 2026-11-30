# Mono OS — PROJECT_NOTES

## 📋 Обзор проекта

**Mono OS** — собственная современная оболочка рабочего стола Windows с уникальным дизайном, интерфейсом и функциональностью. В перспективе проект может развиваться в полноценную самостоятельную операционную систему.

---

## ✅ Подтверждённые архитектурные решения

### Технологический стек
- **Язык:** C# (.NET 10) — для максимальной совместимости с Windows API
- **UI Framework:** WinUI 3 (Windows App SDK 2.7) — современный Fluent-дизайн, XAML для декларативного UI
- **Архитектура:** MVVM (CommunityToolkit.Mvvm 8.4.2, partial properties) + сервисы-синглтоны до внедрения DI-контейнера
- **Развёртывание:** unpackaged-приложение (WindowsPackageType=None), self-contained рантайм WinAppSDK

### Модульная структура

> ⚠️ **Целевая схема, а не текущее состояние.** Реализованы (и лежат в
> этом репозитории) только Mono Desktop/Taskbar, Mono Themes, Mono Settings,
> Mono Files и встроенные приложения (Calculator, Notes, Mono Web). Остальные
> пункты ниже — замысел, кода для них нет.

Проект разделён на независимые компоненты:
1. **Mono Desktop** — рабочий стол с живыми обоями, виджетами, интерактивными элементами
2. **Mono Taskbar** — собственная панель задач (дополнения к стандартной)
3. **Mono Island** — интерактивная плавающая панель (AI-ассистент, быстрые действия)
4. **Mono Themes** — система тем оформления (светлая/тёмкая/кастомные)
5. **Mono Personalization** — персонализация (обои, шрифты, звуки, анимации)
6. **Mono App Manager** — управление установленными приложениями
7. **Mono AI** — локальный искусственный интеллект (LLM-интеграция через LM Studio)
8. **Mono Gaming** — игровой режим (FPS boost, dark mode, фокусировка)
9. **Mono Settings** — централизованные настройки системы
10. **Mono Update** — система обновлений компонентов

### Принципы разработки
- Модульность: каждый компонент независим и может быть обновляться отдельно
- Производительность: минимальное потребление памяти, асинхронные операции
- Безопасность: работа только внутри workspace, без замены Explorer.exe
- Масштабируемость: архитектура позволяет добавлять новые компоненты

---

## 📁 Предложенная структура проекта

```
MonoOS/
├── src/
│   ├── MonoDesktop/
│   │   ├── Desktop.xaml
│   │   ├── Desktop.xaml.cs
│   │   ├── Widgets/
│   │   └── LiveWallpaper/
│   ├── MonoTaskbar/
│   │   ├── Taskbar.xaml
│   │   ├── Taskbar.xaml.cs
│   │   └── QuickLaunch/
│   ├── MonoIsland/
│   │   ├── Island.xaml
│   │   ├── Island.xaml.cs
│   │   └── AIAssistant/
│   ├── MonoThemes/
│   │   ├── ThemeEngine.cs
│   │   └── Themes/
│   ├── MonoPersonalization/
│   │   ├── PersonalizationSettings.cs
│   │   └── CustomizationPanel.xaml
│   ├── MonoAppManager/
│   │   ├── AppListViewModel.cs
│   │   └── PackageInstaller.cs
│   ├── MonoAI/
│   │   ├── AIEngine.cs
│   │   ├── LLMClient.cs
│   │   └── PromptTemplates.cs
│   ├── MonoGaming/
│   │   ├── GameMode.cs
│   │   └── PerformanceBoost.cs
│   ├── MonoSettings/
│   │   ├── SettingsHub.cs
│   │   └── SettingsPanel.xaml
│   ├── MonoUpdate/
│   │   ├── UpdateChecker.cs
│   │   └── Installer.cs
│   └── Shared/
│       ├── Models/
│       ├── Services/
│       ├── Utils/
│       └── Constants.cs
├── docs/
│   ├── PROJECT_NOTES.md
│   ├── ARCHITECTURE.md
│   └── API.md
├── tests/
├── LICENSE
└── README.md
```

---

## 🚀 План реализации (MVP)

### Этап 1: Базовая структура (.NET 8 WPF)
- [ ] Создать проект MonoDesktop с MVVM архитектурой
- [ ] Реализовать ThemeEngine для переключения светлой/тёмкой темы
- [ ] Добавить базовую структуру Shared (Models, Services, Utils)

### Этап 2: Рабочий стол и виджеты
- [ ] Desktop.xaml — основной контейнер рабочего стола
- [ ] Виджет часов/датчика времени
- [ ] Живые обои с минимальной нагрузкой на CPU

### Этап 3: Панель задач (дополнения)
- [ ] QuickLaunch — быстрый запуск приложений
- [ ] System tray extensions

### Этап 4: Mono Island (AI-ассистент)
- [ ] Плавающая панель с AI-интерфейсом
- [ ] Интеграция с LM Studio через HTTP API

---

## ⚠️ Ограничения и правила безопасности

1. **Не удалять** исходные файлы без разрешения
2. **Не изменять** системную оболочку Windows (Explorer.exe)
3. **Работать только внутри workspace** — не трогать системные папки
4. **Windows Defender** остаётся активным
5. **Резервные копии** создаются перед масштабными изменениями

---

## 📊 Текущее состояние

- **Статус:** Stage 12 «Техническая стабилизация» — завершён (12.1–12.6)
- **Коммиты Stage 12:** `7acae2e` → `c328850` → `4ad84be` → `ce7bf7b` → `866f30f` → `58a61aa`
- **Версия:** 0.1.0 — единый источник `MonoDesktop.csproj` → `Core/MonoAppInfo`
- **Тесты: 532/532**, сборка x64 — 0 ошибок

### 🛠 Stage 12 — техническая стабилизация (визуального редизайна НЕТ)

Этап исправления функциональных ошибок. Все первопричины подтверждены по
коду и реальным данным в `%LocalAppData%\MonoOS`; регрессии закрыты тестами.

**Esc и Dock в Overlay (12.1).** Обе проблемы имели одну первопричину.
Ветка Esc для панели быстрых настроек вызывала `AnimateOverlay(show:false)`
и `UpdateDockOverlay()`, но **не сбрасывала** `_quickSettingsOpen`; флаг жил
до перезапуска, поэтому `OverlayOpen` оставался `true` и Dock навсегда терял
автоскрытие. Закрытие панели собрано в единый `HideQuickSettings`; свитчер и
лаунчер дополнительно сверяются с намерением (`_*Open`), а не с `Visibility`
(во время анимации закрытия элемент ещё `Visible` и повторный Esc игнорировался).
В `Motion.AnimateOverlay` найдена отдельная гонка: колбэк завершения скрытия
срабатывал уже после нового показа и принудительно ставил `Collapsed` —
введено поколение анимации на элемент.

**Закрепления Dock после перезапуска (12.1).** Две независимые причины:
- ключ кэша иконок записывался как `SHA256(lower(path))`, а читался как
  `SHA256(path)` — для путей с заглавными буквами иконка не находилась
  никогда. Правило собрано в `Core/IconKey` и общее для записи и чтения;
- закрепление MSIX-приложения получало имя «Microsoft»
  (`Path.GetFileNameWithoutExtension` от `shell:AppsFolder\Pkg!App` берёт
  первый сегмент AUMID), а иконка не извлекалась вовсе. Добавлен
  `Core/LaunchPathInfo`; `DockService.Pin` принимает имя и ключ иконки из
  каталога приложений.

**Ярлыки за пределами сетки (12.2).** Зона ярлыков — 240 DIP = 2 колонки,
а `PixelsToCell`/`Normalize`/`FirstFreeCell` клампили колонку техническим
максимумом 63: бросок правее хоста сохранял ярлык в невидимой колонке
(в реальном `desktop.json` был `column: 2`). Введено ограничение **видимой**
зоной; `Normalize` возвращает ярлыки из невидимых колонок, не теряя их;
`DesktopPage` считает строки и колонки из фактического размера хоста
(DIP — DPI учтён WinUI) и не пересчитывает до первой раскладки.

**Порядок приложений в Dock (12.3).** `MonoAppSession` документировал
«порядок первого открытия», но хранил данные в `HashSet` — после
Close/Reopen чип переезжал. Хранилище переведено на упорядоченные списки;
`MinimizedApps` отдаёт свёрнутые в порядке открытия, а не сворачивания.
Публичный контракт не изменился, сравнение Id осталось без учёта регистра.

**Версии (12.4).** Карточка стола показывала hardcoded «v0.2.0» при
`<Version>0.1.0</Version>` в csproj. Введён `Core/MonoAppInfo`: версия
читается из сборки, задаётся только в csproj (`Version`, явные
`AssemblyVersion`/`FileVersion`, `Product` = Mono OS). About, Settings и
карточка берут одно и то же значение.

**Сборка решения (12.5).** `MonoDesktop.Tests` в `MonoOS.sln` была смаплена
на «Any CPU» для x64 — тест-хост собирался без архитектуры и WinAppSDK
self-contained падал на инициализации (`BadImageFormatException 0x8007000B`),
то есть валился каждый тест. Конфигурации смаплены на x64/x86.
`RuntimeIdentifier` на уровне решения SDK отклоняет намеренно (NETSDK1134):
**RID задаётся только на проекте.**

**Команды сборки (актуальные):**
```bash
# сборка решения
dotnet build MonoOS.sln -p:Platform=x64
# полный набор тестов
dotnet test MonoOS.sln -p:Platform=x64
# публикация x64 (RID — на проекте, не на решении)
dotnet publish src/MonoDesktop/MonoDesktop.csproj -p:Platform=x64 -r win-x64
```

**Аудит кода (12.6).** `TaskbarView` — не мёртвый код: это Dock в
`ShellWindow.xaml`. `DockStripBuilder` используется `DockService` и покрыт
тестами. Удалены действительно неиспользуемые
`DockChipItem.LaunchVisibility/PinVisibility/UnpinVisibility/WindowOpsVisibility`
(видимость меню перенесена в code-behind из-за WMC9999),
`DesktopIconItem.MovePreviewTo`, `ThemeModeItem`; убран тернарник с
одинаковыми ветвями в `DockStripBuilder`. Обработчик `OnSwitcherClick`
существовал без пункта меню — добавлен пункт «Переключить окна».

### 🔧 Stage 11 — Dock, сессия приложений, жесты

- **11.1 Запуск ярлыка одиночным нажатием.** Запуск был привязан к
  `DoubleTapped`, а захват указателя ломал распознавание двойного клика.
  `Core/DesktopIconGesture` разделяет клик и перенос по порогу 6 DIP.
- **11.2 «Свернуть» сворачивает ПРИЛОЖЕНИЕ, а не оболочку.** Запрос уходил в
  Win32-минимизацию `ShellWindow` и исчезала вся Mono. `MonoAppSession.Minimize`
  убирает страницу с экрана, но оставляет приложение ОТКРЫТЫМ в Dock
  (полоска в доке горит); `MinimizeMonoAppMessage` обрабатывает оболочка.
- **11.3 Автоскрытие Dock.** `Core/DockVisibilityState` — чистая логика
  (настройка, открытая поверхность, наведение на кромку, задержка 350 мс);
  курсор опрашивается через `GetCursorPos`, потому что над WebView2
  XAML-события указателя не приходят. Режим резервирования места включает
  только Desktop/AlwaysVisible; на странице приложения Dock — оверлей.
  Настройка «Скрывать Dock при работе с приложением» в Mono Settings.

### 🔧 Stage 10 — аудит и исправление найденных дефектов

Каждый дефект найден по факту (диагностика/воспроизведение), не по догадке.

**Окна приложений (10.1).** Встроенные приложения не имели кнопок управления.
Добавлена единая шапка `Controls/MonoAppHeader` (иконка, имя, «На рабочий стол»,
Свернуть, Развернуть, Закрыть) в Calculator, Notes, Browser. Проверено в живом
UI: `IsIconic=True` после «Свернуть», `IsZoomed=True` после «Развернуть»,
«На рабочий стол» выгружает страницу. `Core/MonoAppSession` хранит, какие
приложения открыты/активно; Esc закрывает любую не-десктопную страницу
(проверено: Esc в Settings → рабочий стол). Settings получил кнопку «На рабочий стол».

**Цикл жизни страниц (10.4–10.6).** Три разных дефекта:
- `GoToDesktop` использовал `Frame.GoBack()` — после цепочки Калькулятор →
  Заметки «Домой» вёл назад в Калькулятор. Теперь всегда `Navigate(DesktopPage)`
  с очисткой стека;
- `Frame.CacheSize` по умолчанию 10 держал закрытые страницы живыми: браузер
  с WebView2 продолжал занимать память и сеть после закрытия, а повторное
  открытие создавало второй экземпляр. `CacheSize=0` — закрытие реально
  освобождает ресурсы (состояние сохраняют синглтон-VM);
- `BrowserPage.OnUnloaded` останавливает навигацию, закрывает WebView2 и
  сбрасывает вкладки (`BrowserTabSet.Reset`).

**Перетаскивание ярлыков (10.2).** Первопричина «значка запрета»: `Canvas`
внутри `ItemsControl` измеряется 0×0 — области приёма Drag&Drop не существовало.
Обработчики `PointerPressed/Moved/Released` на элементе `DataTemplate` тоже не
вызывались (пустой журнал при заведомо доставленных кликах). Решение: обработчики
на хосте ярлыков + захват указателя, порог 6 DIP отделяет клик от переноса.
Геометрия вынесена в `DesktopShortcutLayout` (CellToPixels, PixelsToCell с
округлением и клампами, HitTest, ExceedsDragThreshold) — покрыта 16 тестами.

**Переключение языка (10.3).** Раскладка только отображалась. Добавлен
`KeyboardLayoutInterop`: `GetInstalledLayouts`, `GetNextLayout`, `Activate`
через `WM_INPUTLANGCHANGEREQUEST` в окно переднего плана (штатный механизм
Windows). Плитка «Раскладка» реально переключает и перечитывает фактическое
состояние; при неудаче — честный статус.

**Браузер (10.1, 10.4).** Скачок содержимого при обновлении: `ProgressBar`
показывался через `Visibility` и сдвигал WebView2 на 2 px — высота индикатора
теперь зарезервирована всегда. Тормоза вкладок: `SyncTabs` делал `Clear/Add`
(пересоздание визуального дерева на каждую навигацию) — заменено точечным
обновлением; вкладки компактнее, активная выделяется.

**Переключатель окон (10.1).** Первопричина пустого списка:
`WindowFilterRules` исключает ВСЕ окна процесса Mono, а встроенные приложения —
страницы оболочки, не окна Win32. `SwitcherViewModel` объединяет открытые
приложения Mono (активное первым) и окна Windows, обновляет снапшот перед
показом. Проверено: Ctrl+Alt+T открывает свитчер с «Заметки» и «Калькулятор».

**Утечки и потокобезопасность (10.3, 10.5).**
- `HoverScale` не отписывался от `PointerEntered/Exited/SizeChanged` — обработчики
  накапливались при каждой навигации; добавлена отписка в `Unloaded`;
- автосохранение Notes меняло `ObservableCollection` из фонового потока таймера
  (WinUI требует UI-поток) — запись marshal-ится через `DispatcherQueue`;
- при закрытии окна `Unloaded` страницы может не вызваться — `Closed` оболочки
  принудительно дописывает несохранённую заметку;
- Calculator возвращает фокус в поле выражения при повторном `Loaded`
  (после восстановления из свёрнутого окна).

### 🖥 Рабочий стол с ярлыками (Stage 9.1, `267a60e`)
- `Core/DesktopShortcutsStore`: `DesktopShortcutDto` (Id/Name/Kind/Target/IconKey/Column/Row); `DesktopShortcutLayout` — занятость ячеек, первая свободная (сверху вниз, до 64 колонок), `Move` со свапом при коллизии, `Add` с дедупом по Id, `Remove`, `Normalize` (клампы + разведение коллизий, ничего не теряется)
- `ViewModels/DesktopViewModel`: `DesktopIconItem` с готовыми `ImageSource`/`Visibility` (без x:Bind-функций — ограничение WinAppSDK 2.7), реальные PNG-иконки из кэша, монограмма как fallback
- `Pages/DesktopPage`: Canvas-сетка 104×100, двойной клик, drag&drop с переносом ячейки, контекстное меню («Открыть»/«Удалить с рабочего стола»), часы и карточка бренда сохранены
- Лаунчер: контекстное меню плитки — «Закрепить на рабочем столе» / «Закрепить в Dock»; удаление ярлыка НЕ удаляет приложение
- Тесты: 12 (раскладка, коллизии, нормализация, дедуп)

### 🧮 Mono Calculator (Stage 9.2, `edaf441`)
- `Core/CalculatorEngine`: рекурсивный спуск — `+ - * / % ^`, скобки, унарный минус, право-ассоциативная степень, десятичные с точкой и запятой, `× ÷ −`, проценты (`50%` = 0.5), `pi`/`e`; деление на ноль и ошибки ввода → понятные сообщения; `Format` — до 12 значащих без плавающего мусора
- `CalculationHistoryStore`: история на 50 записей, атомарно (VersionedFile)
- `CalculatorPage`: 20 клавиш, живой результат, история, копирование результата, клавиатура (цифры, операторы, Enter, Esc, Backspace, numpad, Ctrl+C), светлая/тёмная тема
- Реестр встроенных приложений: `Core/MonoAppCatalog` + `Messages/OpenMonoAppMessage` — Id → страница оболочки; встроенные приложения всегда первые в лаунчере и имеют глиф
- Открытие: лаунчер, меню Mono, ярлык рабочего стола (двойной клик), чип дока
- Тесты: 35 движка + 11 реестра приложений

### 📝 Mono Notes (Stage 9.3, `f0b8e3a`)
- `Core/Notes`: `DeriveTitle` (первая непустая строка, до 60 символов), `BodyLines` — поддержка `\r` (WinUI TextBox), `\r\n`, `\n`; `Create`/`Update`/`Remove`/`Search`/`SortByUpdatedDescending`; `Normalize` чинит пустые Id/заголовки, дубли Id не теряют заметки
- `NotesViewModel`: автосохранение с debounce 700 мс, `FlushPending` при смене заметки и уходе со страницы; **ошибка записи не теряет текст** (IsDirty + SaveErrorText + повтор при следующей записи)
- `NotesPage`: список с превью/датой/удалением, редактор, поиск, Ctrl+S, автофокус, честные статусы (нет файла/повреждён/недоступен/будущая версия)
- Тесты: 25 (логика, хранилище, восстановление из `.bak`, `.corrupt`, автосохранение, сбой записи)
- **Найден и исправлен дефект:** заголовок из TextBox содержал весь текст — строки делились только по `\n`

### 🌐 Mono Browser (Stage 9.4, `d6e4d73`)
- `Core/Browser`: `BrowserAddress` (URL vs поиск, домены/localhost/IP, **запрет `javascript:`/`data:`** из адресной строки, читаемое отображение), `BrowserDataLogic` (закладки без дублей, история на 300 с дедупом подряд), `BrowserHistoryStack` (назад/вперёд с обрезкой «вперёд»), `BrowserTabState`/`BrowserTabSet` (активная вкладка всегда валидна, последняя не закрывается)
- `BrowserPage`: WebView2, **отдельный профиль Mono** (`WEBVIEW2_USER_DATA_FOLDER` → `browser-data`), адресная строка (Enter/Esc), прогресс, вкладки, панель закладок/истории, новые окна открываются вкладками Mono
- Ошибки загрузки: разбор `WebErrorStatus` на понятные сообщения + панель «Повторить»/«На главную»; недоступный Runtime — сообщение с инструкцией
- Тесты: 44 (адресная логика, закладки, история, стек, вкладки, хранилища)
- **Найдены и исправлены 3 дефекта:** заголовок страницы терялся (Navigate сбрасывал его до записи в историю); вычисляемые поля сериализовались в файл; `example.com/page` парсился как поиск

### 🎬 Анимации и системные панели (Stage 9.5, `d3c05a4`)
- `Design/Motion` — **единая система**: один набор длительностей (120/180/260/300 мс) и одна кривая для всего приложения; `AnimationsEnabled` читает системную настройку «уменьшить движение» — при выключенном движении состояние применяется мгновенно; `AnimateOverlay` (лаунчер, переключатель окон), `AnimateThemeChange`, `AnimateHoverScale`, `AnimateHighlight`; всё на composition-слое, без бесконечных анимаций; `HoverScale` переведён на Motion
- `Core/SystemPanels` + `QuickSettingsViewModel` — панель по клику на часы: реальная громкость WASAPI (проверено 42→77), mute, состояние сети, раскладка, переключение темы; календарь 6×7 с понедельника с навигацией по месяцам
- **Недоступные действия честны:** «Bluetooth», «Ночной свет», «Проецировать» неактивны с пояснением, где это настраивается — имитации работы нет
- Тесты: 20 (календарь, быстрые настройки, честность недоступных пунктов)

### 🚑 Восстановление после аварий: heartbeat и Safe Mode (Stage 8.3) — завершён
- **8.3.1 Хранилища** (`9c75243`): `Core/HeartbeatStore` — `HeartbeatDto` (OwnerId/Pid/ExePath/StartedUtc/LastSeenUtc/CleanExit), статусы FirstRun/CleanExit/PossiblyUnclean/AnotherInstanceAlive/Unreadable; **единственный владелец** (OwnerId): `TryUpdateLastSeen`/`TryMarkCleanExit` срабатывают только у владельца — второй экземпляр не может ни обновить, ни «оклеветать» чужой процесс; `RecoveryStateStore` — streak аварий + `SafeModeThreshold=3` + сброс при чистом выходе; `Platform/ProcessIdentityInterop` — **защита от PID-reuse**: PID + полный путь к exe + время старта (допуск 2 с). Тесты сериализованы (`AssemblyInfo.cs`) из-за глобального журнала healings
- **8.3.2 Crash-отчёты** (`3113e31`): `Core/CrashReportStore` — `logs/crash-yyyyMMdd-HHmmss-fff.log` (вид/сообщение/стек/версия/PID/ОС); произвольный IO никогда не бросает; хранятся **последние 10**; ротация удаляет ТОЛЬКО файлы строгого формата `crash-\d{8}-\d{6}-\d{3}(-\d+)?\.log` — посторонние файлы не трогаются (подтверждено тестом, включая NTFS-нюанс регистронезависимости)
- **8.3.3 Сервис и обработчики** (`afcfaa1`): `Core/StartupDecision` (чистая логика: диалог только при реальной аварии, порог → Safe Mode, `--safe-mode`, битый heartbeat = не авария); `Services/RecoveryService` — единственный владелец heartbeat, тик **15 с через Task.Run** (UI не блокируется), при живом втором экземпляре владение не берётся и чужой файл не пишется, clean exit только владельцем + сброс streak; `App` — `AppDomain.UnhandledException` + `TaskScheduler.UnobservedTaskException` → crash-отчёт без повторного падения (`SetObserved`); **исправлен дефект**: метаданные процессов читаются `ReadPrimaryOnly` (БЕЗ `.bak`) — устаревший резерв «воскрешал» ложные аварии (наблюдались streak 3–4 на чистом старте); пользовательские хранилища по-прежнему восстанавливаются из `.bak`
- **8.3.4 Диалоги и Safe Mode UI** (`3c4a62d`): диалог «Mono завершился некорректно» → «Восстановить сессию» / «Начать заново»; диалог после 3 аварий → «Безопасный режим» / «Обычный запуск»; `--safe-mode` — тихий запуск без диалогов; чип **SAFE** в доке (+ событие `SafeModeChanged`, гаснет при обычном запуске); показ только после `Loaded` через `DispatcherQueue.TryEnqueue`, однократно, любой сбой показа → деградация «начать заново» + crash-отчёт; **критический фикс**: `SessionStateService.SuppressWrites` включается ДО первой навигации — исходный `session.json` остаётся байт-в-байт до решения пользователя (подтверждено md5 в рантайме); «Начать заново»/Safe Mode не изменяют `session.json`, `settings.json`, `pinned.json` (побайтовые тесты)
- **8.3.5 Финал:** сквозной сценарий 0→1→2→3 (порог Safe Mode)→штатный выход=0 + `cleanExit=true`; сессия не тронута во время диалогов; PROJECT_NOTES
- **Тесты: 245/245** (+57 за 8.3: heartbeat 23, crash-отчёты 13, recovery-сервис 17, read-only гарантии 2, DI-стабы)
- **Требует ручной проверки владельца:** внешний вид диалогов и чипа SAFE; реальное выключение/перезагрузка Windows (SystemEvents-канал не воспроизводится автоматикой) — пункт 8.7

### 💾 Сохранение и восстановление сессии (Stage 8.2) — завершён
- **8.2.1 `Core/SessionStateStore`** (`697ad8e`): `SessionStateDto` (LastPage/FilesPath/IsFullScreen/SavedUtc) в конверте v1 поверх готового `VersionedFile`; `ResolveRestoredState` — чистая валидация: восстанавливаются только Desktop и Files (**Настройки → Desktop**, решение владельца), недоступная папка → `null` → стартовая из настроек, `::{Drives}` сохраняется, параметр `wasUncleanShutdown` — задел под 8.3 (диалог/safe-mode) без изменения формата. Тема НЕ дублируется (ThemeService/реестр)
- **8.2.2 Сохранение** (`5ad0bb6`): `Services/SessionStateService` — потокобезопасный кэш (`lock` + immutable record), запись при КАЖДОМ изменении страницы/папки/режима; сбои записи проглатываются (сессия не может блокировать закрытие); `Platform/SessionEndWatcher` — `SystemEvents.SessionEnding` (message-only окно НЕ получает broadcast WM_ENDSESSION — потому Win32-канал не годится): колбэк только записывает кэш, **без UI/ожиданий/диалогов**, бюджет ~5 с при записи ≪ с; деградация — SystemEvents недоступен → null, работает запись в `Closed`; хук `Frame.Navigated` покрывает все переходы одним местом; FilesViewModel шлёт смену папки (`OnCurrentPathChanged`); пакет `Microsoft.Win32.SystemEvents 10.0.15`
- **8.2.3 Восстановление** (`29322f0`): `SessionStateService.LoadRestored()` — никогда не бросает; `PendingFilesStartPath` — приоритет папки сессии над стартовой из настроек в конструкторе `FilesViewModel`; старт навигирует на восстановленную страницу; оконный режим по сессии (выход из fullscreen после инициализации presenter, возможен короткий визуальный скачок — известное поведение)
- **OperationJournal при выходе НЕ изменяется и НЕ очищается** — прерванные операции честно репортятся следующим запуском (8.4.5)
- **Тесты: 188/188** (+25 за 8.2: SessionStateStore 13, SessionStateService+watcher 12 — включая многопоточность, заблокированный файл, corrupt-политику)
- **Рантайм-проверки:** стартовая запись session.json (v1, camelCase); восстановление Files+Documents+оконный режим; graceful-закрытие (`CloseMainWindow`) — финальная запись `Closed`, чистый выход; невалидный вручную созданный JSON корректно отсеян политикой 8.4.4 (`.corrupt-<ts>` сохранён)
- **Требует ручной проверки владельца:** реальное выключение/перезагрузка Windows с открытым Mono (SystemEvents-канал не воспроизводится без logoff/shutdown) — пункт в 8.7; восстановление после закрытия Mono вручную через UI

### 🛡 Стабильность и восстановление (Stage 8) — 8.4 завершён
- **8.4.1 `Core/MonoDataPaths`** (`7836368`): ЕДИНСТВЕННАЯ точка путей данных (%LocalAppData%\MonoOS: settings/pinned/appcatalog/operations.json, icons, logs, backups; легаси-лог %TEMP% сохранён); все сервисы переведены, значения путей не изменились
- **8.4.2 `Core/AtomicFile`** (`5e47c36`): атомарная запись — temp в той же папке + `FileOptions.WriteThrough` + `Flush(flushToDisk:true)` → `File.Replace` с `.bak` (предыдущая валидная версия) либо `File.Move` при первой записи; осиротевший `.mono-tmp` чистится при следующей записи; блокировки/ошибки — 3 повтора с паузами, затем исключение наверх (старый файл цел); статусы `Ok / FromBackup / Missing / Unavailable` — **недоступный файл никогда не считается битым**; ограничение: защита только внутрипроцессная (межпроцессная придёт с single-instance в 8.1)
- **8.4.3 `Core/VersionedFile`** (`9e4db01`): конверт `{"v":1,"data":…}` (camelCase) поверх AtomicFile; **легаси Stage 7 (без конверта) читается как v1** — данные пользователей не теряются; статусы + `Corrupt`/`UnknownVersion`; `SettingsStore`, `PinnedAppsStore`, `AppCatalogCache` мигрированы (контракты вызывающих не менялись); UnknownVersion не применяется и не перезаписывается
- **8.4.4 Политика битых файлов** (`4ce962a`): `VersionedFile.ReadRestoring` — битый + валидный `.bak` (проверка целостности И версии резерва) → самовосстановление (`File.Copy` резерва, `.bak` остаётся валидным), битые байты сохраняются как `.corrupt-<timestamp>`; битый без резерва → дефолты в памяти, файл сохранён, автоперезаписи нет; UnknownVersion/Unavailable — никаких действий; журнал healings + уведомления пользователю (`Core/DataHealthNotices` + `Services/DataRecoveryService`) на странице Настроек; ничего не удаляется никогда
- **8.4.5 `Core/OperationJournal`** (`d3820c4`): `operations.json` (atomic+версионный) — записи Running на каждую copy/move/delete, финализация Completed/Cancelled/Failed; уникальные ID — поддержка параллельных операций; «Interrupted» помечается только ПОСЛЕ показа пользователю (не повторяется); честный отчёт в Mono Files при старте (папки, количество, «данные могли скопироваться не полностью») + подсчёт осиротевших `.mono-copy-*` — **подсчёт, удаление запрещено (решение владельца)**; для 8.2: активные операции читаются из журнала (Running)
- **Тесты: 163/163** (+52 за 8.4: MonoDataPaths 7, AtomicFile 12, VersionedFile/stores 11, CorruptPolicy 10, OperationJournal 12)
- **Скрытый дефект устранён:** битый pinned.json раньше молча возвращал пустой список → первая операция закрепления перезаписывала файл пустотой; теперь конструктивно исключено
- **Решения владельца:** автозапуск выключен по умолчанию; восстановление после аварии — диалог + safe-mode после 3 аварий; бэкап пока только ручной; логи 7 дней/10 crash-отчётов + лимит размера; закрытие окна = полный выход; карточка «Диагностика» будет; цели производительности — после реальных замеров
- **Разрушительные тесты — только на генерируемых данных во временных папках;** Explorer/Defender/механизмы восстановления Windows не затрагиваются

### ⚡ Mono Daily Experience (Stage 7)
- **7.1 Иконки окон** (`25341ff`): `WindowInfo/WindowCandidate.ExePath` (QueryFullProcessImageName, PROCESS_QUERY_LIMITED_INFORMATION, fallback на имя процесса); IconCache достроен (GetPathForExe); док и Switcher показывают реальные иконки, fallback — буква
- **7.2 Закрепления в доке** (`3b6cd14`): `Core/PinnedAppsStore` (`%LocalAppData%\MonoOS\pinned.json`), чистая `Core/DockStripBuilder` (слияние закреплений и живых окон, нормализация путей), `Services/DockService`; чипы: клик=запуск/фокус-свернуть, ПКМ-меню (Открыть/Закрепить/Открепить/Свернуть/Развернуть/Закрыть) — видимость пунктов в `MenuFlyout.Opening` (x:Bind-Visibility в MenuFlyout → WMC9999)
- **7.3 Настройки** (`07a8f9d`): `Core/SettingsStore` (`settings.json`: FilesStartFolder), `Services/MonoSettingsService`, страница `SettingsPage` в меню Mono («Настройки»); тема — System/Light/Dark через ThemeService (радио); стартовая папка Mono Files влияет на запуск; блок «О системе»; без пустых плейсхолдеров
- **7.4 Мультивыбор + буфер Windows** (`07a8f9d`): ListView `SelectionMode=Extended`, Ctrl+C/X/V/A/Ctrl+A; системный буфер через `DataPackage.SetStorageItems` (Copy/Move) — копирование/вырезание/вставка в ОБЕ стороны Mono Files ↔ Проводник; вставка из внешнего буфера через `Clipboard.GetContent` + `GetStorageItemsAsync`
- **Безопасность перемещения**: переработано `CopyOrMoveAsync` — префлайт-проверки (самоперемещение/перемещение в собственного потомка запрещены), запись в целевой файл, удаление источников ТОЛЬКО после полного успешного копирования; конфликт «Пропустить» на move отменяет удаление источников (раньше источник терялся при skip/cancel — критический фикс)
- **7.5 Системный трей** (`d0be5c8`): компактные индикаторы в доке — громкость (WASAPI `IAudioEndpointVolume` через COM, `Platform/AudioInterop`), сеть (WinRT `NetworkInformation`: подключение/доступ/профиль, Wi-Fi или Ethernet), язык активной раскладки (`GetKeyboardLayout` окна переднего плана); флайаут громкости: слайдер + «Без звука» (MonoSwitch); опрос раз в секунду через общий ClockService (без системных колбэков), сбои гасятся (нет аудио/сети — индикаторы не роняют док)
- **Чистая логика**: `Core/TrayIndicators` (глифы громкости/сети, текст сети, KLID→«ENG/РУС…», клампинг 0..100) — полностью покрыта тестами
- **Тесты: 111/111** (+25: TrayIndicators)
- **Сборка:** `dotnet test tests/MonoDesktop.Tests/MonoDesktop.Tests.csproj -p:Platform=x64` (для WinAppSDK 2.7 self-contained обязательна архитектура: без `-p:Platform=x64` тестирующий хост падает BadImageFormat 0x8007000B). Команда приведена к актуальной форме в Stage 12.5 — RID на решение не передаётся.
- **Рантайм-проверка:** запуск x64 exe — старт чистый (лог %TEMP%\mono_crash.log без исключений), закрытие корректное

### 🖥 App Launcher + Window Management (Stage 6)
- **Platform/** — изолированный Win32/WinRT-слой (без логики решений): WindowInterop (EnumWindows/DWM-cloaked/операции/фокус), AppDiscovery (PackageManager MSIX + Start Menu .lnk через IShellLinkW), AppLauncher (IApplicationActivationManager / ShellExecute), IconCache (SHGetFileInfo HICON→PNG, SHA256-ключи, `%LocalAppData%\MonoOS\icons`), HotkeyRegistration + MessageWindow (RegisterHotKey на message-only окне — безопасный Alt+Tab, без хуков клавиатуры)
- **WindowMonitorService**: снапшот каждые 1,5 с → WindowFilterRules → WindowCatalogDiff → события; **WindowActionsService**: операции окон
- **Полоса окон в доке**: моно-чипы (буква), индикатор активного, клик=фокус/свернуть, ПКМ=Свернуть/Развернуть/Закрыть
- **Лаунчер**: выпадающая acrylic-сетка над доком (660×480), 172 приложения с **настоящими иконками** (PNG-кэш), поиск, клик=запуск (+закрытие), MSIX через ActivationManager, .lnk через ShellExecute
- **Switcher**: Ctrl+Alt+T → acrylic-оверлей (сетка окон, стрелки/Enter/Tab/Esc, клик), выбранным становится окно переднего плана; RegisterHotKey на message-only окне (`Platform/MessageWindow`). ВАЖНО: Alt+Tab зарезервирован системой Windows (RegisterHotKey → error 1409 даже без Mono, проверено диагностикой) — перехват возможен только через LL-хуки (рискованно, не используем); физический Alt+Tab открывает системный переключатель
- **Исправленные проблемы**: x:Bind к record в DataTemplate падал runtime-кастомом (AppEntry → sealed class + AppTileItem-обёртка с ImageSource); x:Bind-функции в GridView-шаблоне + ImageSource-биндинги вызывали WMC9999-краш компилятора (ru-локаль WinAppSDK 2.7) → биндинги через item-свойства; MSIX-логотипы не-PNG форматов (JPG/SVG) валидируются сигнатурой; недоступные .lnk отфильтровываются
- **Тесты: 86/86** (+18: WindowFilterRules 9, WindowCatalogDiff 5, стартовые 4)

### 📁 Mono Files (Stage 5)

### 📁 Mono Files (Stage 5)
- **Модуль:** `MonoFiles/` (страница + VM) + `Services/FileOperationsService` + `MonoFiles/Archives/` + чистая логика `Core/` (MonoPathFormatter, MonoPathMatcher, ConflictResolver, SafePathValidator)
- **Функции:** навигация (история/вверх/адрес/диски), детали-список (имя/размер/изменён/тип, глифы MDL2), открытие через Windows Launcher, создание папки, переименование, удаление → Корзина (SHFileOperation), копирование/вырезание/вставка, перемещение, прогресс+отмена+конфликты (Overwrite/Skip/KeepBoth/Cancel + «для всех»), поиск (мгновенный фильтр + глубокий рекурсивный 200/6), свойства (рекурсивная статистика)
- **Архивы:** ZIP/TAR/GZ — встроенный .NET (чтение+создание); RAR/7Z — SharpCompress 1.0 (MIT), только чтение; создание RAR невозможно по лицензии RARLAB (unRAR-ограничение); 7Z-создание отложено (нестабильный API 1.0), изолировано адаптером
- **Безопасность:** SafePathValidator — Zip Slip (traversal/absolute/drive/prefix), небезопасные записи пропускаются с отчётом; подтверждение удаления; перезапись только по решению пользователя; автозапуск из архивов исключён
- **Тесты: 68/68** (+28: MonoPathFormatter 10, ConflictResolver 9, SafePathValidator 8, ArchiveRoundtrip 6 — включая реальную Zip Slip-атаку)
- **Точки входа:** иконка 📁 Файлы в QuickLaunch дока + пункт «Файлы» в меню Mono

### 🌗 Системная тема и меню (Stage 4)
- **ThemeService v2**: режим Default = ЖИВОЕ следование системной теме Windows (`UISettings.ColorValuesChanged` → диспетчеризация на UI + дебаунс дублей 500 мс); Default разрешается явно в Light/Dark на корневом элементе — детерминированный живой переключатель
- **`EffectiveThemeChanged(bool isDark)`** — событие фактической темы: UI (тумблер) синхронизируется с подавлением применения — цикл SetTheme→событие→SetTheme исключён
- **Меню Mono живое**: пункт fullscreen (динамический текст) + рабочий «О программе» (открывает окно, меню закрывается автоматически) + плейсхолдер «Настройки — скоро»
- **AboutWindow**: карточка Mono 460×620 по центру, без resize — версия из сборки (0.1.0), Windows из реестра (DisplayVersion + build.UBR), архитектура OSArchitecture, © из атрибутов сборки
- **MonoSwitch** (`Controls/`): hitbox-фикс — пилюля 52×28 на базе Button, вся видимая область кликабельна (у нативного ToggleSwitch интерактивная зона не совпадала с видимой пилюлей — первопричина); бегунок 150 мс; UIA: rect 52×28 точный
- **Тесты: 20/20** (+6 MonoSystemInfo, +1 Default-persistence; ThemeService-диспетчер внедряется через Initialize → тесты без COMException)
- **Ручные проверки владельца:** hitbox многократно, живая смена системной темы (Настройки → Персонализация → Цвета), окно «О программе»

### 🧩 Функциональность (Stage 3)
- **DI**: `Microsoft.Extensions.DependencyInjection` 10.0.15; ЕДИНСТВЕННАЯ точка доступа — `App.Services` (правило: никаких контейнеров в компонентах); ThemeService, ClockService, ViewModel-и — синглтоны
- **ClockService**: один таймер 1 с на всё приложение; `MonoTimeFormatter` (`Core/`) — чистое форматирование без WinUI, покрыто тестами
- **ClockWidget**: большие часы MonoDisplay(64) «HH:mm» + «пятница, 27 ноября» прямо на обоях (правый верх, WidgetsHost); общий ClockService → всегда синхронны с доком
- **Адаптивная Aura**: позиции пятен — относительные якоря (0.78/0.31, 0.25/0.72, 0.55/0.88), пересчёт на SizeChanged → корректно при любом разрешении и resize
- **HoverScale** (`Design/`): composition-масштаб из центра (GPU): кнопка Mono ×1.04, карточка ×1.02; 150 мс
- **Тесты**: `tests/MonoDesktop.Tests` (xUnit), 13 тестов — MonoTimeFormatter (5), ThemeService: реестр (6), смок WinExe-совместимости (2); `dotnet test` зелёный. Совместимость WinExe-ссылки подтверждена (Plan A; Plan B MonoDesktop.Core не понадобился)
- **Проверки:** обе темы — часы (док+виджет) синхронны с системным временем, тик подтверждён на границе минуты; сборка 0/0

### 🎨 Дизайн-система (Stage 2)
- **Концепция:** белый минимализм, строгий монохромный UI, цвет — только в Aura-обоях и статусах
- **`Design/Tokens.xaml`** — палитры Light/Dark, монохромный акцент + переопределение Fluent-акцента, радиусы, отступы, Aura-градиенты
- **`Design/Typography.xaml`** — шкала MonoDisplay(64)/TitleL(36)/Title(28)/Subtitle(20)/BodyL(16)/Body(14)/Caption(12)/Label(11)
- **`Design/Styles.Cards.xaml` + Shadow.cs** — elevation E1–E3, ThemeShadow (приёмник — обои)
- **`Design/Animations.cs`** — вход виджетов (composition, 350 мс, каскад)
- **Плавающий док** — акриловая капсула XL, чип Mono, тумблер темы, часы

### 🏗 Оболочка (Stage 1 + фиксы)
- ShellWindow (fullscreen, F11 через KeyDown — без бейджа акселератора) → Frame → DesktopPage + TaskbarView
- Меню Mono: пункт fullscreen — живой toggle (текст синхронен состоянию через FullScreenChangedMessage)
- Темы: реестр HKCU\Software\MonoOS; без регрессий — часы/дата, F11, меню

### 🧭 Осознанные компромиссы
- Service Locator (`App.Services`) вместо constructor injection — ограничение XAML-активации WinUI; миграция на фабрики ViewModel — при появлении сложных модулей
- `IsDarkThemeEffective` вне тестового покрытия (требует живой Application.Current)

---

*Документ обновлён: 29.11.2026*