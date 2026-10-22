using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pos.Core;

/// <summary>
/// The remote actor of one LAN Server request. It is resolved fresh from persistent stores for every
/// request (never from the Server UI's signed-in user) and exposed to the existing services through
/// <see cref="AuthSession"/> while <see cref="PosRequestActorScope"/> is active.
/// </summary>
public sealed class PosRequestActor
{
    public PosRequestActor(UserAccount user, WorkSession? workSession)
    {
        ArgumentNullException.ThrowIfNull(user);
        User = user;
        WorkSession = workSession is { Status: WorkSessionStatus.Open } && workSession.UserId == user.Id ? workSession : null;
        Principal = AuthSession.BuildPrincipal(user, "LanBearer");
    }

    public UserAccount User { get; }
    public WorkSession? WorkSession { get; }
    public ClaimsPrincipal Principal { get; }
}

/// <summary>Async-flowing scope binding one remote LAN actor to the current server request.</summary>
public static class PosRequestActorScope
{
    private static readonly AsyncLocal<PosRequestActor?> Ambient = new();

    public static PosRequestActor? Current => Ambient.Value;

    public static IDisposable Enter(PosRequestActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var previous = Ambient.Value;
        Ambient.Value = actor;
        return new Restore(previous);
    }

    private sealed class Restore(PosRequestActor? previous) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) Ambient.Value = previous;
        }
    }
}

/// <summary>One invocation of a shared service contract, sent by a Client to its pinned Server.</summary>
public sealed record LanServiceCall(string Service, string Method, IReadOnlyList<JsonElement> Arguments);

/// <summary>Server reply. Exactly one of <see cref="Value"/> (possibly JSON null) or <see cref="Fault"/> is meaningful.</summary>
public sealed record LanServiceReply(JsonElement? Value, LanServiceFault? Fault);

/// <summary>A business fault that the shared UI already knows how to present (same exception type and message).</summary>
public sealed record LanServiceFault(string Kind, string Message);

/// <summary>Client side transport of the shared remote service layer.</summary>
public interface ILanServiceInvoker
{
    /// <summary>Returns the JSON result, or throws the same exception type the Server-side service threw.</summary>
    Task<JsonElement?> InvokeServiceAsync(LanServiceCall call, CancellationToken cancellationToken = default);
}

/// <summary>
/// Exposure rule for one shared service contract. Every call still runs the Server's own service graph,
/// including its Authorized* wrappers, with the remote actor bound by <see cref="PosRequestActorScope"/>.
/// The rule adds the route-level checks the Server UI's router performs before a page can use the service.
/// </summary>
public sealed record LanRemoteServiceRule(
    Type Contract,
    IReadOnlyList<PosPermission> AnyPermission,
    bool RequiresOpenShift = true,
    IReadOnlyCollection<string>? DeniedMethods = null,
    IReadOnlyCollection<string>? AllowedMethods = null,
    IReadOnlyDictionary<string, IReadOnlyList<PosPermission>>? MethodAnyPermissions = null,
    IReadOnlyCollection<string>? NoShiftMethods = null)
{
    public string Name => Contract.FullName!;
}

public static class LanRemoteServiceSignature
{
    /// <summary>Stable overload key: method name plus non-CancellationToken parameter types.</summary>
    public static string Of(MethodInfo method) =>
        method.Name + "(" + string.Join(",", WireParameters(method).Select(parameter => TypeName(parameter.ParameterType))) + ")";

    public static IReadOnlyList<ParameterInfo> WireParameters(MethodInfo method) =>
        [.. method.GetParameters().Where(parameter => parameter.ParameterType != typeof(CancellationToken))];

    private static string TypeName(Type type)
    {
        if (type.IsByRef) type = type.GetElementType()!;
        if (!type.IsGenericType) return type.FullName ?? type.Name;
        var definition = type.GetGenericTypeDefinition().FullName ?? type.Name;
        return definition + "[" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + "]";
    }

    /// <summary>All callable methods of a contract including inherited interface members.</summary>
    public static IReadOnlyList<MethodInfo> Methods(Type contract) =>
        [.. new[] { contract }.Concat(contract.GetInterfaces())
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(method => !method.IsSpecialName || method.Name.StartsWith("get_", StringComparison.Ordinal))
            .Where(method => !method.IsGenericMethodDefinition)];

    /// <summary>The payload type of a method result: T for Task&lt;T&gt;/ValueTask&lt;T&gt;, null for Task/ValueTask/void.</summary>
    public static Type? PayloadType(MethodInfo method)
    {
        var type = method.ReturnType;
        if (type == typeof(void) || type == typeof(Task) || type == typeof(ValueTask)) return null;
        if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Task<>) || type.GetGenericTypeDefinition() == typeof(ValueTask<>)))
            return type.GetGenericArguments()[0];
        return type;
    }
}

/// <summary>Serializer shared by both ends. Tuples are fields, so they are included.</summary>
public static class LanRemoteServiceJson
{
    public static readonly JsonSerializerOptions Options = Create(redactSecrets: false);

    /// <summary>Server-side writer: credential material never leaves the Server.</summary>
    public static readonly JsonSerializerOptions ServerOptions = Create(redactSecrets: true);

    private static JsonSerializerOptions Create(bool redactSecrets)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            MaxDepth = 64,
        };
        if (redactSecrets) options.Converters.Add(new RedactedUserAccountConverter());
        options.Converters.Add(new ReadOnlySetConverterFactory());
        options.Converters.Add(new PrimaryConstructorConverterFactory());
        return options;
    }

    /// <summary>
    /// POS records often add convenience constructors next to their primary constructor, which the
    /// default serializer refuses to choose between. Reads use the constructor with the most parameters
    /// (the record's primary constructor) and then any remaining settable properties.
    /// </summary>
    private sealed class PrimaryConstructorConverterFactory : JsonConverterFactory
    {
        private readonly ConcurrentDictionary<Type, bool> _applies = new();

        public override bool CanConvert(Type typeToConvert) => _applies.GetOrAdd(typeToConvert, static type =>
            type.IsClass && !type.IsAbstract && type != typeof(string) &&
            type.Namespace?.StartsWith("Pos.", StringComparison.Ordinal) == true &&
            !typeof(System.Collections.IEnumerable).IsAssignableFrom(type) &&
            type.GetConstructor(Type.EmptyTypes) is null &&
            type.GetConstructors().Length > 1 &&
            !type.GetConstructors().Any(constructor => constructor.IsDefined(typeof(JsonConstructorAttribute), false)));

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(PrimaryConstructorConverter<>).MakeGenericType(typeToConvert))!;
    }

    private sealed class PrimaryConstructorConverter<T> : JsonConverter<T> where T : class
    {
        private static readonly ConstructorInfo Constructor = typeof(T).GetConstructors()
            .OrderByDescending(constructor => constructor.GetParameters().Length).First();
        private static readonly ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> WriteOptions = [];

        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return null;
            if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException($"Expected an object for {typeof(T).Name}.");
            using var document = JsonDocument.ParseValue(ref reader);
            var members = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in document.RootElement.EnumerateObject()) members[property.Name] = property.Value;
            var parameters = Constructor.GetParameters();
            var arguments = new object?[parameters.Length];
            for (var index = 0; index < parameters.Length; index++)
            {
                var parameter = parameters[index];
                arguments[index] = members.TryGetValue(parameter.Name!, out var element)
                    ? element.Deserialize(parameter.ParameterType, options)
                    : parameter.HasDefaultValue ? parameter.DefaultValue
                    : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
            }
            var value = (T)Constructor.Invoke(arguments);
            var covered = parameters.Select(parameter => parameter.Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (covered.Contains(property.Name) || property.SetMethod is not { IsPublic: true } ||
                    property.GetIndexParameters().Length > 0 || !members.TryGetValue(property.Name, out var element)) continue;
                property.SetValue(value, element.Deserialize(property.PropertyType, options));
            }
            return value;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            // Writing needs no constructor; serialize with the same converters minus this factory.
            var writeOptions = WriteOptions.GetValue(options, static source =>
            {
                var clone = new JsonSerializerOptions(source);
                for (var index = clone.Converters.Count - 1; index >= 0; index--)
                    if (clone.Converters[index] is PrimaryConstructorConverterFactory) clone.Converters.RemoveAt(index);
                return clone;
            });
            JsonSerializer.Serialize(writer, value, writeOptions);
        }
    }

    /// <summary>Password hashes are Server-only; a Client account projection carries an empty hash.</summary>
    private sealed class RedactedUserAccountConverter : JsonConverter<UserAccount>
    {
        public override UserAccount? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, UserAccount value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value with { PasswordHash = "" }, Options);
    }

    /// <summary>IReadOnlySet&lt;T&gt; (e.g. role permission claims) round-trips as a HashSet.</summary>
    private sealed class ReadOnlySetConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert.IsInterface && typeToConvert.IsGenericType &&
            typeToConvert.GetGenericTypeDefinition() == typeof(IReadOnlySet<>);

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(
                typeof(ReadOnlySetConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;
    }

    private sealed class ReadOnlySetConverter<T> : JsonConverter<IReadOnlySet<T>>
    {
        public override IReadOnlySet<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            JsonSerializer.Deserialize<HashSet<T>>(ref reader, options);

        public override void Write(Utf8JsonWriter writer, IReadOnlySet<T> value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.ToArray(), options);
    }
}

/// <summary>Maps exceptions to faults on the Server and back to the same exception type on the Client.</summary>
public static class LanRemoteServiceFaults
{
    public const string GenericMessage = "Máy chủ không xử lý được yêu cầu. Thử lại hoặc kiểm tra nhật ký máy chủ.";

    public static LanServiceFault From(Exception error) => error switch
    {
        UnauthorizedAccessException => new("Unauthorized", error.Message),
        CheckoutOperationException => new("InvalidOperation", error.Message),
        ObjectDisposedException => new("Failure", GenericMessage),
        InvalidOperationException => new("InvalidOperation", error.Message),
        ArgumentException => new("Argument", error.Message),
        KeyNotFoundException => new("KeyNotFound", error.Message),
        InvalidDataException => new("InvalidData", error.Message),
        NotSupportedException => new("NotSupported", error.Message),
        TimeoutException => new("Timeout", error.Message),
        FormatException => new("Format", error.Message),
        IOException => new("IO", error.Message),
        _ => new("Failure", GenericMessage),
    };

    public static Exception ToException(LanServiceFault fault) => fault.Kind switch
    {
        "Unauthorized" => new UnauthorizedAccessException(fault.Message),
        "InvalidOperation" => new InvalidOperationException(fault.Message),
        "Argument" => new ArgumentException(fault.Message),
        "KeyNotFound" => new KeyNotFoundException(fault.Message),
        "InvalidData" => new InvalidDataException(fault.Message),
        "NotSupported" => new NotSupportedException(fault.Message),
        "Timeout" => new TimeoutException(fault.Message),
        "Format" => new FormatException(fault.Message),
        "IO" => new IOException(fault.Message),
        _ => new InvalidOperationException(string.IsNullOrWhiteSpace(fault.Message) ? GenericMessage : fault.Message),
    };
}

public enum LanServiceDispatchStatus { Ok, BadRequest, Forbidden, NotFound }

public sealed record LanServiceDispatchResult(LanServiceDispatchStatus Status, LanServiceReply? Reply);

/// <summary>
/// Server side of the shared remote service layer. Resolves the Server's own registered service for an
/// allowlisted contract, binds the remote actor and invokes the requested method. It never adds a new
/// business rule: authorization, shift, licence and transactional behaviour are the existing services'.
/// </summary>
public sealed class LanRemoteServiceDispatcher(Func<Type, object?> resolve, IEnumerable<LanRemoteServiceRule>? rules = null)
{
    private readonly Func<Type, object?> _resolve = resolve;
    private readonly Dictionary<string, LanRemoteServiceRule> _rules = (rules ?? LanRemoteServiceCatalog.Rules).ToDictionary(rule => rule.Name, StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(Type, string), MethodInfo?> _methods = new();

    public async Task<LanServiceDispatchResult> DispatchAsync(LanServiceCall? call, PosRequestActor actor,
        CancellationToken cancellationToken = default)
    {
        if (call is null || string.IsNullOrWhiteSpace(call.Service) || string.IsNullOrWhiteSpace(call.Method) ||
            call.Arguments is null || call.Arguments.Count > 32 || call.Method.Length > 1024)
            return new(LanServiceDispatchStatus.BadRequest, null);
        if (!_rules.TryGetValue(call.Service, out var rule)) return new(LanServiceDispatchStatus.NotFound, null);

        // Same route-level policy the Server UI applies before a page can use the service.
        if (!actor.User.IsActive || !actor.User.RoleIsActive) return new(LanServiceDispatchStatus.Forbidden, null);
        if (rule.AnyPermission.Count > 0 && !rule.AnyPermission.Any(actor.User.Permissions.Contains))
            return Fault(new UnauthorizedAccessException("Tài khoản không có quyền thực hiện thao tác này."));
        if (rule.RequiresOpenShift && rule.NoShiftMethods?.Contains(MethodName(call.Method), StringComparer.Ordinal) != true &&
            actor.WorkSession is null)
            return Fault(new UnauthorizedAccessException("Cần mở ca làm việc trước khi thao tác."));
        if (rule.DeniedMethods?.Contains(MethodName(call.Method)) == true)
            return new(LanServiceDispatchStatus.Forbidden, null);

        var method = _methods.GetOrAdd((rule.Contract, call.Method), key => LanRemoteServiceSignature.Methods(key.Item1)
            .FirstOrDefault(candidate => LanRemoteServiceSignature.Of(candidate) == key.Item2));
        if (method is null) return new(LanServiceDispatchStatus.NotFound, null);
        if (rule.AllowedMethods is not null && !rule.AllowedMethods.Contains(method.Name, StringComparer.Ordinal))
            return new(LanServiceDispatchStatus.Forbidden, null);
        if (rule.MethodAnyPermissions?.TryGetValue(method.Name, out var methodPermissions) == true &&
            !methodPermissions.Any(actor.User.Permissions.Contains))
            return Fault(new UnauthorizedAccessException("Tài khoản không có quyền thực hiện thao tác này."));

        var parameters = method.GetParameters();
        var wire = LanRemoteServiceSignature.WireParameters(method);
        if (wire.Count != call.Arguments.Count) return new(LanServiceDispatchStatus.BadRequest, null);
        var arguments = new object?[parameters.Length];
        var wireIndex = 0;
        try
        {
            for (var index = 0; index < parameters.Length; index++)
            {
                if (parameters[index].ParameterType == typeof(CancellationToken)) { arguments[index] = cancellationToken; continue; }
                arguments[index] = call.Arguments[wireIndex++].Deserialize(parameters[index].ParameterType, LanRemoteServiceJson.Options);
            }
        }
        catch (Exception error) when (error is JsonException or NotSupportedException or ArgumentException)
        {
            return new(LanServiceDispatchStatus.BadRequest, null);
        }

        var target = _resolve(rule.Contract);
        if (target is null) return new(LanServiceDispatchStatus.NotFound, null);
        if (!await BindActorArgumentsAsync(parameters, arguments, actor).ConfigureAwait(false))
            return Fault(new UnauthorizedAccessException("Thông tin người thao tác không khớp phiên đăng nhập."));
        using (PosRequestActorScope.Enter(actor))
        {
            try
            {
                var raw = method.Invoke(target, arguments);
                var value = await AwaitAsync(raw).ConfigureAwait(false);
                if (rule.Contract == typeof(IManagerApprovalService) && value is UserAccount approver)
                    GrantApproval(actor.User.Id, approver.Id);
                var payload = LanRemoteServiceSignature.PayloadType(method);
                JsonElement? element = payload is null
                    ? null
                    : JsonSerializer.SerializeToElement(value, payload, LanRemoteServiceJson.ServerOptions);
                return new(LanServiceDispatchStatus.Ok, new LanServiceReply(element, null));
            }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            {
                return Fault(error.InnerException);
            }
            catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                return Fault(error);
            }
        }
    }

    // A Client names the people involved in an operation, but identity is never taken from its payload:
    // actor/cashier/shift arguments are always replaced by the bearer's Server-side records (shared pages
    // pass placeholders such as "session" that the Server's own wrappers also substitute); an approver must
    // be approved through this Server for this actor and each grant is consumed by one operation within the grant window.
    private static readonly TimeSpan ApprovalLifetime = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<(string Actor, string Approver), DateTimeOffset> _approvals = new();

    private void GrantApproval(string actorId, string approverId)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var pair in _approvals) if (pair.Value <= now) _approvals.TryRemove(pair.Key, out _);
        _approvals[(actorId, approverId)] = now.Add(ApprovalLifetime);
    }

    private async Task<bool> BindActorArgumentsAsync(ParameterInfo[] parameters, object?[] arguments, PosRequestActor actor)
    {
        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = parameters[index];
            switch (arguments[index])
            {
                case LoyaltyLedgerEntry reservation when parameter.Name == "reservation":
                    if (reservation.Type != LoyaltyLedgerEntryType.Reserve || reservation.ActorId != actor.User.Id ||
                        reservation.WorkSessionId != actor.WorkSession?.Id)
                        return false;
                    break;
                case UserAccount supplied when parameter.Name == "approver":
                    if (!_approvals.TryRemove((actor.User.Id, supplied.Id), out var expires) || expires <= DateTimeOffset.UtcNow ||
                        _resolve(typeof(IUserStore)) is not IUserStore users ||
                        await users.FindByIdAsync(supplied.Id).ConfigureAwait(false) is not { IsActive: true, RoleIsActive: true } approver)
                        return false;
                    arguments[index] = approver;
                    break;
                case UserAccount:
                    arguments[index] = actor.User;
                    break;
                case WorkSession:
                    if (actor.WorkSession is null) return false;
                    arguments[index] = actor.WorkSession;
                    break;
                case var _ when parameter.ParameterType == typeof(string) && parameter.Name == "actorId":
                    arguments[index] = actor.User.Id;
                    break;
                case var _ when parameter.ParameterType == typeof(string) && parameter.Name == "workSessionId":
                    arguments[index] = actor.WorkSession?.Id;
                    break;
            }
        }
        return true;
    }

    private static string MethodName(string signature)
    {
        var open = signature.IndexOf('(');
        return open < 0 ? signature : signature[..open];
    }

    private static LanServiceDispatchResult Fault(Exception error) =>
        new(LanServiceDispatchStatus.Ok, new LanServiceReply(null, LanRemoteServiceFaults.From(error)));

    private static async Task<object?> AwaitAsync(object? raw)
    {
        switch (raw)
        {
            case Task task:
                await task.ConfigureAwait(false);
                var type = task.GetType();
                return type.IsGenericType && type.GetProperty("Result") is { } result && result.PropertyType.Name != "VoidTaskResult"
                    ? result.GetValue(task)
                    : null;
            case ValueTask valueTask:
                await valueTask.ConfigureAwait(false);
                return null;
            default:
                if (raw is not null && raw.GetType().IsGenericType && raw.GetType().GetGenericTypeDefinition() == typeof(ValueTask<>))
                {
                    var asTask = (Task)raw.GetType().GetMethod("AsTask")!.Invoke(raw, null)!;
                    return await AwaitAsync(asTask).ConfigureAwait(false);
                }
                return raw;
        }
    }
}

/// <summary>
/// Client side of the shared remote service layer: an implementation of a shared service contract whose
/// every call is executed by the Server. Events cannot cross the wire and are ignored.
/// </summary>
public class LanRemoteServiceProxy : DispatchProxy
{
    private static readonly MethodInfo TypedCall = typeof(LanRemoteServiceProxy)
        .GetMethod(nameof(CallTypedAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly MethodInfo TypedValueTaskCall = typeof(LanRemoteServiceProxy)
        .GetMethod(nameof(CallTypedValueTaskAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private ILanServiceInvoker _invoker = null!;
    private Type _contract = null!;

    public static T Create<T>(ILanServiceInvoker invoker) where T : class
    {
        ArgumentNullException.ThrowIfNull(invoker);
        var proxy = Create<T, LanRemoteServiceProxy>();
        var self = (LanRemoteServiceProxy)(object)proxy;
        self._invoker = invoker;
        self._contract = typeof(T);
        return proxy;
    }

    public static object Create(Type contract, ILanServiceInvoker invoker)
    {
        var factory = typeof(LanRemoteServiceProxy).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == nameof(Create) && method.IsGenericMethodDefinition)
            .MakeGenericMethod(contract);
        return factory.Invoke(null, [invoker])!;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        args ??= [];
        if (targetMethod.IsSpecialName && (targetMethod.Name.StartsWith("add_", StringComparison.Ordinal) ||
            targetMethod.Name.StartsWith("remove_", StringComparison.Ordinal)))
            return null; // Server-side events do not cross the wire.

        var parameters = targetMethod.GetParameters();
        var cancellationToken = CancellationToken.None;
        var wire = new List<JsonElement>();
        for (var index = 0; index < parameters.Length; index++)
        {
            if (parameters[index].ParameterType == typeof(CancellationToken))
            {
                if (args[index] is CancellationToken token) cancellationToken = token;
                continue;
            }
            wire.Add(JsonSerializer.SerializeToElement(args[index], parameters[index].ParameterType, LanRemoteServiceJson.Options));
        }
        var call = new LanServiceCall(_contract.FullName!, LanRemoteServiceSignature.Of(targetMethod), wire);
        var returnType = targetMethod.ReturnType;

        if (returnType == typeof(Task)) return CallVoidAsync(call, cancellationToken);
        if (returnType == typeof(ValueTask)) return new ValueTask(CallVoidAsync(call, cancellationToken));
        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
            return TypedCall.MakeGenericMethod(returnType.GetGenericArguments()[0]).Invoke(this, [call, cancellationToken]);
        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(ValueTask<>))
            return TypedValueTaskCall.MakeGenericMethod(returnType.GetGenericArguments()[0]).Invoke(this, [call, cancellationToken]);

        // Synchronous members (for example a configuration flag) block on a transport that never
        // captures the UI synchronization context.
        var result = Task.Run(() => _invoker.InvokeServiceAsync(call, cancellationToken)).GetAwaiter().GetResult();
        if (returnType == typeof(void)) return null;
        return Read(result, returnType);
    }

    private async Task CallVoidAsync(LanServiceCall call, CancellationToken cancellationToken) =>
        await _invoker.InvokeServiceAsync(call, cancellationToken).ConfigureAwait(false);

    private async Task<T> CallTypedAsync<T>(LanServiceCall call, CancellationToken cancellationToken)
    {
        var result = await _invoker.InvokeServiceAsync(call, cancellationToken).ConfigureAwait(false);
        return (T)Read(result, typeof(T))!;
    }

    private ValueTask<T> CallTypedValueTaskAsync<T>(LanServiceCall call, CancellationToken cancellationToken) =>
        new(CallTypedAsync<T>(call, cancellationToken));

    private static object? Read(JsonElement? element, Type type)
    {
        if (element is not { } value || value.ValueKind == JsonValueKind.Null || value.ValueKind == JsonValueKind.Undefined)
            return type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;
        return value.Deserialize(type, LanRemoteServiceJson.Options);
    }
}
