using System;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;

namespace MonoDesktop.Design;

/// <summary>
/// ЕДИНАЯ система анимаций Mono OS (Stage 9.5).
///
/// Характер: сдержанный премиум — короткие длительности, один easing на всё
/// приложение, без бесконечных и «прыгающих» эффектов.
///
/// Правила:
/// 1. Один источник длительностей (<see cref="Durations"/>) и кривой
///    (<see cref="Easing"/>) — компоненты не задают свои магические числа.
/// 2. Анимации идут на composition-слое (GPU), не меняют layout.
/// 3. Системная настройка «уменьшить движение» (SPI_GETCLIENTAREAANIMATION)
///    полностью отключает движение — остаётся только мгновенное состояние.
/// 4. Нет бесконечных анимаций: каждый эффект завершается сам.
/// </summary>
public static class Motion
{
    /// <summary>Длительности Mono OS (мс).</summary>
    public static class Durations
    {
        /// <summary>Микро-отклик: hover, нажатие кнопки.</summary>
        public const int Micro = 120;

        /// <summary>Быстрый переход: подсветка дока, смена темы.</summary>
        public const int Fast = 180;

        /// <summary>Стандартный вход панели/меню.</summary>
        public const int Normal = 260;

        /// <summary>Крупные поверхности: лаунчер, переключатель окон.</summary>
        public const int Overlay = 300;
    }

    /// <summary>Фирменная кривая Mono: мягкий вход, плавное завершение.</summary>
    public static (Vector2 Control1, Vector2 Control2) Easing
        => (new Vector2(0.2f, 0.8f), new Vector2(0.2f, 1.0f));

    private static bool? _animationsEnabled;

    /// <summary>
    /// Разрешено ли движение. Читается из системной настройки Windows
    /// «Уменьшить движение» (UISettings.AnimationsEnabled); кэшируется.
    /// </summary>
    public static bool AnimationsEnabled
    {
        get
        {
            _animationsEnabled ??= ReadSystemAnimationSetting();
            return _animationsEnabled.Value;
        }
    }

    /// <summary>Сброс кэша (тесты и смена настройки в реальном времени).</summary>
    public static void RefreshSystemSetting()
        => _animationsEnabled = ReadSystemAnimationSetting();

    private static bool ReadSystemAnimationSetting()
    {
        try
        {
            var animationsEnabled = new UISettings().AnimationsEnabled;
            return animationsEnabled;
        }
        catch
        {
            // Настройка недоступна — считаем, что движение разрешено.
            return true;
        }
    }

    internal static CubicBezierEasingFunction CreateEasing(Compositor compositor)
    {
        var (c1, c2) = Easing;
        return compositor.CreateCubicBezierEasingFunction(c1, c2);
    }

    /// <summary>
    /// Показ/скрытие крупной панели: fade + лёгкий scale (0.98 → 1).
    /// При выключенном движении состояние применяется мгновенно.
    ///
    /// Гонка закрытия и повторного открытия (найдена при Esс → открыть):
    /// колбэк завершения анимации скрытия срабатывал ПОСЛЕ нового показа и
    /// принудительно ставил Visibility=Collapsed — панель «мигала» пустой.
    /// Каждое новое действие увеличивает поколение элемента; завершение
    /// применяет скрытие только если поколение не изменилось.
    /// </summary>
    public static void AnimateOverlay(FrameworkElement element, bool show, int durationMs = Durations.Overlay)
    {
        ArgumentNullException.ThrowIfNull(element);

        var generation = BumpGeneration(element);

        if (!AnimationsEnabled)
        {
            element.Opacity = show ? 1 : 0;
            element.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = CreateEasing(compositor);

        visual.CenterPoint = new Vector3(
            (float)(element.ActualWidth / 2), (float)(element.ActualHeight / 2), 0f);

        var duration = TimeSpan.FromMilliseconds(durationMs);

        if (show)
        {
            element.Visibility = Visibility.Visible;
            element.Opacity = 1;

            var opacityIn = compositor.CreateScalarKeyFrameAnimation();
            opacityIn.InsertKeyFrame(0f, 0f);
            opacityIn.InsertKeyFrame(1f, 1f, easing);
            opacityIn.Duration = duration;
            visual.StartAnimation("Opacity", opacityIn);

            var scaleIn = compositor.CreateVector3KeyFrameAnimation();
            scaleIn.InsertKeyFrame(0f, new Vector3(0.98f, 0.98f, 1f));
            scaleIn.InsertKeyFrame(1f, Vector3.One, easing);
            scaleIn.Duration = duration;
            visual.StartAnimation("Scale", scaleIn);
        }
        else
        {
            var opacityOut = compositor.CreateScalarKeyFrameAnimation();
            opacityOut.InsertKeyFrame(0f, visual.Opacity);
            opacityOut.InsertKeyFrame(1f, 0f, easing);
            opacityOut.Duration = TimeSpan.FromMilliseconds(Math.Min(durationMs, Durations.Fast));

            // Скрываем ровно после завершения анимации (без таймеров-догадок),
            // но только если за это время элемент не начали показывать снова.
            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            visual.StartAnimation("Opacity", opacityOut);
            batch.Completed += (_, _) =>
            {
                if (GenerationOf(element) != generation)
                {
                    return; // панель уже показывают заново — скрытие отменено
                }

                element.Opacity = 0;
                element.Visibility = Visibility.Collapsed;
                element.Opacity = 1; // сброс для следующего показа
            };
            batch.End();
        }
    }

    // ================== Поколение анимации элемента ==================

    // Слабая таблица: ключи не удерживают элементы в памяти.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, GenerationBox>
        Generations = new();

    private sealed class GenerationBox
    {
        public int Value;
    }

    private static int BumpGeneration(FrameworkElement element)
        => ++Generations.GetOrCreateValue(element).Value;

    private static int GenerationOf(FrameworkElement element)
        => Generations.TryGetValue(element, out var box) ? box.Value : 0;

    /// <summary>
    /// Плавная смена темы: короткое затемнение-осветление содержимого.
    /// Не бесконечная и не мешает вводу (только Opacity composition-слоя).
    /// </summary>
    public static void AnimateThemeChange(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (!AnimationsEnabled)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = CreateEasing(compositor);

        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(0f, 1f);
        animation.InsertKeyFrame(0.5f, 0.72f, easing);
        animation.InsertKeyFrame(1f, 1f, easing);
        animation.Duration = TimeSpan.FromMilliseconds(Durations.Fast * 2);

        visual.StartAnimation("Opacity", animation);
    }

    /// <summary>Hover-масштаб элемента (док, иконки, плитки).</summary>
    public static void AnimateHoverScale(FrameworkElement element, float targetScale)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (!AnimationsEnabled)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = CreateEasing(compositor);

        visual.CenterPoint = new Vector3(
            (float)(element.ActualWidth / 2), (float)(element.ActualHeight / 2), 0f);

        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(0f, visual.Scale);
        animation.InsertKeyFrame(1f, new Vector3(targetScale, targetScale, 1f), easing);
        animation.Duration = TimeSpan.FromMilliseconds(Durations.Micro);

        visual.StartAnimation("Scale", animation);
    }

    /// <summary>Акцентная подсветка изменения состояния (например, активный чип дока).</summary>
    public static void AnimateHighlight(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (!AnimationsEnabled)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = CreateEasing(compositor);

        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(0f, 0.55f);
        animation.InsertKeyFrame(1f, 1f, easing);
        animation.Duration = TimeSpan.FromMilliseconds(Durations.Fast);

        visual.StartAnimation("Opacity", animation);
    }

    /// <summary>
    /// Первое появление стеклянной капсулы Dock (Stage 13.7): лёгкий подъём
    /// снизу с проявлением. Запускается один раз при старте — не на каждом
    /// показе из автоскрытия, иначе панель «прыгала» бы при каждом наведении.
    ///
    /// Сдвиг анимируется через Offset визуала, а не Translation: у Dock есть
    /// RenderTransform (выезд за край), а Translation у такого элемента
    /// анимировать нельзя — WinUI бросает «property cannot be animated».
    /// </summary>
    public static void AnimateDockEntrance(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (!AnimationsEnabled)
        {
            return;
        }

        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(element);
            var compositor = visual.Compositor;
            var easing = CreateEasing(compositor);

            var opacity = compositor.CreateScalarKeyFrameAnimation();
            opacity.InsertKeyFrame(0f, 0f);
            opacity.InsertKeyFrame(1f, 1f, easing);
            opacity.Duration = TimeSpan.FromMilliseconds(Durations.Normal);
            visual.StartAnimation("Opacity", opacity);

            var offset = compositor.CreateVector3KeyFrameAnimation();
            offset.InsertKeyFrame(0f, new Vector3(0f, 10f, 0f));
            offset.InsertKeyFrame(1f, Vector3.Zero, easing);
            offset.Duration = TimeSpan.FromMilliseconds(Durations.Normal);
            visual.StartAnimation("Offset", offset);
        }
        catch (Exception)
        {
            // Вход — украшение: при недоступности composition-свойства
            // панель просто появляется сразу, работа Dock не страдает.
        }
    }
}
