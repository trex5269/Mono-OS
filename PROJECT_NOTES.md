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

- **Статус:** Stage 2 (дизайн-система Mono) — завершён
- **Коммиты:** `b5d659f` Stage 0 → `ff9a6d2` Stage 1 → Stage 2 (дизайн-система)

### 🎨 Дизайн-система (Stage 2)
- **Концепция:** белый минимализм, строгий монохромный UI, цвет — только в Aura-обоях и статусах
- **`Design/Tokens.xaml`** — палитры Light/Dark (Bg1-2, Surface1-3, Text1-3, Hairline1-2), монохромный акцент + системное переопределение Fluent-акцента (AccentFillColor*, SystemAccent*, ToggleSwitch*), радиусы (S8/M12/L16/XL20/Pill), отступы, Aura-градиенты
- **`Design/Typography.xaml`** — шкала MonoDisplay(64)/TitleL(36)/Title(28)/Subtitle(20)/BodyL(16)/Body(14)/Caption(12)/Label(11)
- **`Design/Styles.Cards.xaml`** — карточки E2, плоские E0, док E3 + attached-тени (`Design/Shadow.cs`, ThemeShadow, приёмник — обои)
- **`Design/Animations.cs`** — вход виджетов (composition, GPU, кривая 0.2/0.8/0.2/1, 350 мс, каскад через EntranceDelay)
- **Плавающий док** — акриловая капсула (InAppBackdrop, XL-радиус, margin 12/14), circular-чип Mono
- **`Controls/WallpaperView`** — Aura-обои: базовый градиент + 3 «дышащих» RadialGradient-пятна (14–22 c, GPU); оригиналы-референсы — `Assets/Wallpapers/`
- **Проверки:** обе темы (Dark/Light) — запуск, тумблер, часы, все элементы; сборка 0 ошибок/0 предупреждений

### 🏗 Оболочка (Stage 1)
- ShellWindow (полноэкранный режим, F11) → Frame → DesktopPage + TaskbarView (док)
- Без регрессий: часы/дата, переключение тем (реестр HKCU\Software\MonoOS), F11, меню Mono

---

*Документ обновлён: 27.11.2026*