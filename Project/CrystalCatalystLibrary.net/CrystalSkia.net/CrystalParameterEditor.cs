using CrystalCatalystLibrary.net;
using System.Drawing;
using System.Globalization;
using CrystalLayout;
using JWCEssentials.net.Binding;

namespace CrystalSkia.net;

/// <summary>A borrowed parameter and an owned presentation. Unbind Host before disposing the editor.</summary>
public interface ICrystalParameterEditor : IDisposable
{
    IParameter Parameter { get; }
    CrystalLayoutHost Host { get; }
    bool Enabled { get; set; }
    string? ValidationError { get; }
    event Action? ValidationChanged;
    /// <summary>Read committed state without refreshing external storage or writing to it.</summary>
    void Synchronize();
    /// <summary>Discard a draft, not the authoritative value.</summary>
    void RevertDraft();
}

/// <summary>Optional coordinated write policy; semantic validation is always performed first.</summary>
public sealed record CrystalParameterWritePolicy(Func<object?, string?> Validate, Action<object?> Write);

/// <summary>Optional shared lifetime and commit implementation for editors. Not required by providers.</summary>
public abstract class CrystalParameterEditor : ICrystalParameterEditor
{
    private readonly CrystalParameterWritePolicy? policy;
    private bool updating, disposed, initialized;
    public IParameter Parameter { get; }
    public CrystalLayoutHost Host { get; }
    public bool Enabled { get => Host.Enabled; set => Host.Enabled = value; }
    public string? ValidationError { get; private set; }
    public event Action? ValidationChanged;
    protected bool Synchronizing => updating;

    protected CrystalParameterEditor(IParameter parameter, CrystalLayoutHost host, CrystalParameterWritePolicy? policy = null)
    {
        Parameter = parameter ?? throw new ArgumentNullException(nameof(parameter));
        Host = host ?? throw new ArgumentNullException(nameof(host));
        this.policy = policy;
    }

    // Call after derived presentation is constructed.
    protected void Initialize()
    {
        if (initialized) throw new InvalidOperationException("Editor already initialized.");
        Synchronize();
        Parameter.ValueChanged += Observed;
        initialized = true;
    }

    protected void SetError(string? error)
    {
        if (ValidationError == error) return;
        ValidationError = error;
        ValidationChanged?.Invoke();
    }

    protected string? Check(object? value) => Parameter.Validate(value) ?? policy?.Validate(value);

    /// <summary>Propose a complete value. A rejected or incomplete draft remains local.</summary>
    public bool TryCommit(object? value, bool preserveDraft = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!Enabled || Parameter.IsReadOnly || updating) return false;
        updating = true;
        try
        {
            if (Check(value) is { } error) { SetError(error); return false; }
            if (policy is null) Parameter.UntypedValue = value;
            else policy.Write(value);
            var actual = Parameter.UntypedValue;
            // Preserve the author's spelling only if their proposed value was accepted as-is.
            SetError(Parameter.Validate(actual));
            Present(actual, preserveDraft && Equals(actual, value));
            return ValidationError is null;
        }
        catch (Exception ex) { SetError(ex.Message); return false; }
        finally { updating = false; }
    }

    private void Observed(IParameter _) { if (!updating) Synchronize(); }

    // External committed changes (including explicit synchronization) supersede all drafts.
    public void Synchronize()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (updating) return;
        updating = true;
        try
        {
            var actual = Parameter.UntypedValue;
            SetError(Parameter.Validate(actual));
            Present(actual, false);
        }
        finally { updating = false; }
    }
    public void RevertDraft() => Synchronize();
    protected abstract void Present(object? actual, bool preserveDraft);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (initialized) Parameter.ValueChanged -= Observed;
        Host.Dispose();
        DisposePresentation();
        ValidationChanged = null;
    }
    protected abstract void DisposePresentation();
}

/// <summary>Construction preferences belong to the composer, not parameter metadata.</summary>
public sealed record CrystalParameterEditorOptions(Func<CrystalTextEditor> CreateTextEditor, AnsiSkiaRenderer Renderer)
{
    public CrystalParameterEditorOptions(AnsiSkiaRenderer renderer)
        : this(() => new CrystalTextEditor(RectangleF.Empty, renderer), renderer) { }
    public CrystalButtonStyle ButtonStyle { get; init; } = CrystalButtonStyle.Default;
    public CrystalSliderStyle SliderStyle { get; init; } = CrystalSliderStyle.Default;
    public Func<object?, string> Format { get; init; } = value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}

/// <summary>Text and invariant-culture scalar editing; optional integer/float stepping or float slider.</summary>
public class CrystalTextParameterEditor : CrystalParameterEditor
{
    private readonly CrystalTextEditor field;
    private readonly CrystalButton? minus, plus;
    private readonly CrystalText? minusText, plusText;
    private readonly double? step;
    private readonly Func<object?, string> format;
    public CrystalTextEditor Field => this.field;
    public CrystalSlider? Slider { get; }

    public CrystalTextParameterEditor(IParameter parameter, CrystalParameterEditorOptions options,
        CrystalParameterWritePolicy? policy = null, double? step = null,
        (float Minimum, float Maximum)? sliderRange = null)
        : this(parameter, options, policy, step, sliderRange, []) { }

    private CrystalTextParameterEditor(IParameter parameter, CrystalParameterEditorOptions options,
        CrystalParameterWritePolicy? policy, double? step, (float Minimum, float Maximum)? sliderRange,
        List<ILayoutParticipant> parts)
        : base(parameter, new CrystalLayoutHost(EditorLayout.Row(parts, step.HasValue, sliderRange.HasValue)), policy)
    {
        if (!Supports(parameter.Meta.ValueType)) throw new ArgumentException("Unsupported text parameter.", nameof(parameter));
        if (step.HasValue && (parameter.Meta.ValueType == typeof(string) || !double.IsFinite(step.Value) || step <= 0 ||
            (parameter.Meta.ValueType == typeof(int) && step.Value != Math.Truncate(step.Value))))
            throw new ArgumentException("Expected positive numeric step.", nameof(step));
        if (sliderRange.HasValue && parameter.Meta.ValueType != typeof(float))
            throw new ArgumentException("Slider requires a float parameter.", nameof(parameter));
        this.step = step;
        format = options.Format;
        field = options.CreateTextEditor();
        field.IsReadOnly = parameter.IsReadOnly;
        var fieldLayout = EditorLayout.Fill("Parameter draft", r => field.Bounds = r);
        if (step.HasValue)
        {
            minusText = new("−", options.Renderer); plusText = new("+", options.Renderer);
            minus = new(minusText) { Style = options.ButtonStyle };
            plus = new(plusText) { Style = options.ButtonStyle };
            minus.Activated += _ => Step(-1); plus.Activated += _ => Step(1);
            parts.Add(minus.Layout); Host.Bind(minus);
        }
        parts.Add(fieldLayout); Host.Bind(fieldLayout, field.OnDraw, field, field);
        if (plus is not null) { parts.Add(plus.Layout); Host.Bind(plus); }
        if (sliderRange is { } range)
        {
            Slider = new(() => (float)Parameter.UntypedValue!, v => TryCommit(v),
                range.Minimum, range.Maximum, CrystalSliderMode.Open) { Style = options.SliderStyle };
            parts.Add(Slider.Layout);
            Host.Bind(Slider.Layout, Slider.OnDraw, parameter.IsReadOnly ? null : Slider, Slider);
        }
        field.Changed += DraftChanged;
        Initialize();
    }

    public static bool Supports(Type type) => type == typeof(string) || type == typeof(int) ||
        type == typeof(float) || type == typeof(double);

    private void DraftChanged()
    {
        if (Synchronizing || !Enabled || Parameter.IsReadOnly) return;
        string draft = field.Text;
        Type type = Parameter.Meta.ValueType;
        object? value = type == typeof(string) ? draft :
            type == typeof(int) && int.TryParse(draft, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? (object)i :
            type == typeof(float) && float.TryParse(draft, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && float.IsFinite(f) ? (object)f :
            type == typeof(double) && double.TryParse(draft, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) ? (object)d : null;
        if (value is null) SetError($"Enter a valid {Parameter.Meta.Name.ToLowerInvariant()}.");
        else TryCommit(value, preserveDraft: true);
    }

    private object? Stepped(int direction)
    {
        if (step is not { } amount) return null;
        var current = Parameter.UntypedValue;
        double next = Convert.ToDouble(current, CultureInfo.InvariantCulture) + direction * amount;
        if (!double.IsFinite(next)) return null;
        if (current is int && next >= int.MinValue && next <= int.MaxValue) return (int)next;
        if (current is float && float.IsFinite((float)next)) return (float)next;
        if (current is double) return next;
        return null;
    }
    public void Step(int direction)
    {
        if (Stepped(direction) is { } next) TryCommit(next);
    }
    protected override void Present(object? actual, bool preserveDraft)
    {
        if (!preserveDraft) field.Text = format(actual);
        if (minus is not null && plus is not null)
        {
            minus.Enabled = !Parameter.IsReadOnly && Stepped(-1) is { } lo && Check(lo) is null;
            plus.Enabled = !Parameter.IsReadOnly && Stepped(1) is { } hi && Check(hi) is null;
        }
        Slider?.Refresh();
    }
    protected override void DisposePresentation()
    {
        field.Changed -= DraftChanged;
        field.Dispose(); Slider?.Dispose(); minus?.Dispose(); plus?.Dispose(); minusText?.Dispose(); plusText?.Dispose();
    }
}

public sealed class CrystalChoiceParameterEditor : CrystalParameterEditor
{
    private readonly CrystalText text;
    public CrystalButton Button { get; }
    private readonly IReadOnlyList<object?> choices;
    private readonly Func<object?, string> format;
    public CrystalChoiceParameterEditor(IParameter parameter, CrystalParameterEditorOptions options,
        CrystalParameterWritePolicy? policy = null)
        : this(parameter, options, policy, []) { }

    private CrystalChoiceParameterEditor(IParameter parameter, CrystalParameterEditorOptions options,
        CrystalParameterWritePolicy? policy, List<ILayoutParticipant> parts)
        : base(parameter, new CrystalLayoutHost(EditorLayout.Row(parts, false, false)), policy)
    {
        format = options.Format;
        choices = parameter.Meta.PermittedValues ?? (parameter.Meta.ValueType == typeof(bool)
            ? new object?[] { false, true } : parameter.Meta.ValueType.IsEnum
                ? Enum.GetValues(parameter.Meta.ValueType).Cast<object?>().ToArray()
                : throw new ArgumentException("Parameter has no choices.", nameof(parameter)));
        if (choices.Count == 0) throw new ArgumentException("Parameter has no choices.", nameof(parameter));
        text = new("", options.Renderer);
        Button = new(text) { Style = options.ButtonStyle, Enabled = !parameter.IsReadOnly };
        Button.Activated += _ => ChooseNext();
        parts.Add(Button.Layout);
        Host.Bind(Button);
        Initialize();
    }
    public void ChooseNext()
    {
        int index = Array.FindIndex(choices.ToArray(), v => Equals(v, Parameter.UntypedValue));
        TryCommit(choices[(index + 1) % choices.Count]);
    }
    protected override void Present(object? actual, bool preserveDraft) =>
        text.Text = format(actual) + " ▸";
    protected override void DisposePresentation() { Button.Dispose(); text.Dispose(); }
}

/// <summary>A standalone bounded interaction projection of an authoritative float parameter.</summary>
public sealed class CrystalSliderParameterEditor : CrystalParameterEditor
{
    public CrystalSlider Slider { get; }

    public CrystalSliderParameterEditor(Parameter<float> parameter, float minimum, float maximum,
        CrystalParameterWritePolicy? policy = null, CrystalSliderStyle? style = null)
        : this(parameter, minimum, maximum, policy, style, []) { }

    private CrystalSliderParameterEditor(Parameter<float> parameter, float minimum, float maximum,
        CrystalParameterWritePolicy? policy, CrystalSliderStyle? style, List<ILayoutParticipant> parts)
        : base(parameter, new CrystalLayoutHost(EditorLayout.Row(parts, false, false)), policy)
    {
        Slider = new(() => parameter.Value, v => TryCommit(v), minimum, maximum, CrystalSliderMode.Open)
            { Style = style ?? CrystalSliderStyle.Default };
        parts.Add(Slider.Layout);
        Host.Bind(Slider.Layout, Slider.OnDraw, parameter.IsReadOnly ? null : Slider, Slider);
        Initialize();
    }

    protected override void Present(object? actual, bool preserveDraft) => Slider.Refresh();
    protected override void DisposePresentation() => Slider.Dispose();
}

internal static class EditorLayout
{
    internal static LayoutParticipant Fill(string name, Action<RectangleF> place) =>
        new((o, s, _) => [new(o, s, name)], (p, at) => place(new(at.X, at.Y, p.Size.Width, p.Size.Height)));

    internal static LayoutParticipant Row(IReadOnlyList<ILayoutParticipant> parts, bool step, bool slider) =>
        new((o, s, orientation) =>
        {
            var slots = new List<LayoutSlot>();
            float x = 0, button = Math.Min(32, s.Width / 4);
            float sliderWidth = slider ? s.Width * .5f : 0;
            for (int i = 0; i < parts.Count; i++)
            {
                float width = slider && i == parts.Count - 1 ? sliderWidth :
                    step && (i == 0 || i == 2) ? button : s.Width - sliderWidth - (step ? 2 * button : 0);
                if (width > 0 && s.Height > 0 && parts[i].Suggest((width, s.Height)).FirstOrDefault() is { } p)
                    slots.Add(new(p, (x, 0)));
                x += width;
            }
            return [new(o, s, "Parameter editor", orientation, slots)];
        }, (p, at) =>
        {
            foreach (var s in p.Children) s.Proposition.Participant.Arrange(s.Proposition, (at.X + s.Offset.X, at.Y + s.Offset.Y));
        });
}
