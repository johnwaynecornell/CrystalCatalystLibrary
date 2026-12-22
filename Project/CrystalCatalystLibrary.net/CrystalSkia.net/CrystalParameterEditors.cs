using JWCEssentials.net.Binding;

namespace CrystalSkia.net;

/// <summary>Read-only resolver for composers. A null offering requests the default.</summary>
public interface ICrystalParameterEditorSource
{
    ICrystalParameterEditor Create(IParameter parameter, string? offering = null);
}

public interface ICrystalParameterEditorProvider
{
    bool CanEdit(IParameter parameter);
    ICrystalParameterEditor Create(IParameter parameter);
}

/// <summary>Composer-owned catalog. Exact parameter overrides precede typed offerings, then
/// providers in registration order; standard defaults are the final fallback.</summary>
public sealed class CrystalParameterEditors(CrystalParameterEditorOptions options) : ICrystalParameterEditorSource
{
    private readonly Dictionary<(Type, string?), Func<IParameter, ICrystalParameterEditor>> typed = [];
    private readonly List<(IParameter Parameter, string? Name, Func<IParameter, ICrystalParameterEditor> Factory)> specific = [];
    private readonly List<(ICrystalParameterEditorProvider Provider, string? Name)> providers = [];

    public void Register<T>(Func<Parameter<T>, ICrystalParameterEditor> create, string? offering = null)
    {
        ArgumentNullException.ThrowIfNull(create);
        CheckName(offering);
        typed.Add((typeof(T), offering), p => create((Parameter<T>)p));
    }

    public void Register(IParameter parameter, Func<IParameter, ICrystalParameterEditor> create, string? offering = null)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(create);
        CheckName(offering);
        if (specific.Any(e => ReferenceEquals(e.Parameter, parameter) && e.Name == offering))
            throw new ArgumentException("Duplicate parameter offering.");
        specific.Add((parameter, offering, create));
    }

    public void Register(ICrystalParameterEditorProvider provider, string? offering = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        CheckName(offering);
        if (providers.Any(e => ReferenceEquals(e.Provider, provider) && e.Name == offering))
            throw new ArgumentException("Duplicate provider offering.");
        providers.Add((provider, offering));
    }

    public void Register(Func<IParameter, bool> canEdit, Func<IParameter, ICrystalParameterEditor> create,
        string? offering = null)
    {
        ArgumentNullException.ThrowIfNull(canEdit);
        ArgumentNullException.ThrowIfNull(create);
        Register(new DelegateProvider(canEdit, create), offering);
    }

    private sealed class DelegateProvider(Func<IParameter, bool> canEdit,
        Func<IParameter, ICrystalParameterEditor> create) : ICrystalParameterEditorProvider
    {
        public bool CanEdit(IParameter parameter) => canEdit(parameter);
        public ICrystalParameterEditor Create(IParameter parameter) => create(parameter);
    }

    public ICrystalParameterEditor Create(IParameter parameter, string? offering = null)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        CheckName(offering);
        ICrystalParameterEditor? result;
        var match = specific.FirstOrDefault(e => ReferenceEquals(e.Parameter, parameter) && e.Name == offering);
        if (match.Factory is not null) result = match.Factory(parameter);
        else if (typed.TryGetValue((parameter.Meta.ValueType, offering), out var factory) &&
            parameter.GetType().IsGenericType && parameter.GetType().GetGenericTypeDefinition() == typeof(Parameter<>))
            result = factory(parameter);
        else if (providers.FirstOrDefault(e => e.Name == offering && e.Provider.CanEdit(parameter)).Provider is { } provider)
            result = provider.Create(parameter);
        else if (offering is null && (parameter.Meta.PermittedValues is { Count: > 0 } ||
            parameter.Meta.ValueType.IsEnum || parameter.Meta.ValueType == typeof(bool)))
            result = new CrystalChoiceParameterEditor(parameter, options);
        else if (offering is null && CrystalTextParameterEditor.Supports(parameter.Meta.ValueType))
            result = new CrystalTextParameterEditor(parameter, options);
        else throw new NotSupportedException($"No editor for {parameter.Meta.ValueType.Name} (offering: {offering ?? "default"}).");
        if (result is null) throw new InvalidOperationException("Provider returned no editor.");
        if (!ReferenceEquals(result.Parameter, parameter))
        {
            result.Dispose();
            throw new InvalidOperationException("Provider returned an editor for a different parameter.");
        }
        return result;
    }

    private static void CheckName(string? name)
    {
        if (name is not null) ArgumentException.ThrowIfNullOrWhiteSpace(name);
    }
}
