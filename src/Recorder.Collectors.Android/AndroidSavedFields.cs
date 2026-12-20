using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Recorder.Collectors.Android;

/// <summary>
/// The saved form of the explorer's state, for continuing an exploration in a later recording. Every instance field of
/// every object reached is written, public or not, so a property added to a screen, an edge or a place is saved without
/// a change here. Screens, edges, places and pictures are written once each and referred to by number, so what refers
/// to the same one still does when read back; a picture's pixels go to a PNG file beside the state. Only the recorder's
/// own types, the collections, the read-only views over them, tuples and plain values are walked: anything else, such as
/// a delegate or a stream, cannot be saved and stops the save with its place named.
/// </summary>
internal static class AndroidSavedFields
{
    /// <summary>The types written once and referred to by number, in the order they are made when read back.</summary>
    internal static readonly Type[] Shared =
        [typeof(AndroidLivePreviewFrame), typeof(AndroidScreenNode), typeof(AndroidPlace), typeof(AndroidNavigationEdge),
            typeof(AndroidInteractionExploration.SlideShowRun)];

    /// <summary>
    /// The read-only views over a collection, as List.AsReadOnly makes one: each is saved as the collection it shows, by
    /// the property that gives it, and made again over that collection when read, so what the view compares by is kept.
    /// </summary>
    private static readonly Dictionary<Type, (Type Shows, string Property)> Views = new()
    {
        [typeof(ReadOnlyCollection<>)] = (typeof(IList<>), "Items"),
        [typeof(ReadOnlyDictionary<,>)] = (typeof(IDictionary<,>), "Dictionary"),
        [typeof(ReadOnlySet<>)] = (typeof(ISet<>), "Set"),
    };

    /// <summary>The type of the collection a read-only view shows, and the property that gives it.</summary>
    private static (Type Shows, PropertyInfo Property)? View(Type type) =>
        type.IsGenericType && Views.TryGetValue(type.GetGenericTypeDefinition(), out var view) ?
            (view.Shows.MakeGenericType(type.GetGenericArguments()),
                type.GetProperty(view.Property, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) ??
                    throw new NotSupportedException($"{type.Name} does not give the collection it shows")) : null;

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Every instance field of a type and its bases, by the name it is saved under.</summary>
    internal static IReadOnlyList<(string Name, FieldInfo Field)> Fields(Type type)
    {
        var fields = new List<(string, FieldInfo)>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var at = type; at is not null && at != typeof(object) && at != typeof(ValueType); at = at.BaseType)
        {
            foreach (var field in at.GetFields(Instance).OrderBy(field => field.MetadataToken))
            {
                var name = names.Contains(field.Name) ? $"{at.Name}.{field.Name}" : field.Name;
                names.Add(name);
                fields.Add((name, field));
            }
        }
        return fields;
    }

    /// <summary>Whether the fields of an object of this type are walked: the recorder's own types, tuples and pairs.</summary>
    internal static bool Walked(Type type) =>
        type.Assembly.GetName().Name?.StartsWith("Recorder.", StringComparison.Ordinal) == true ||
        type.IsGenericType && type.GetGenericTypeDefinition() is var open &&
            (open.FullName?.StartsWith("System.ValueTuple`", StringComparison.Ordinal) == true || open == typeof(KeyValuePair<,>));

    internal static string NameOf(Type type) => type.AssemblyQualifiedName ?? throw new NotSupportedException($"{type} has no name");

    internal static Type TypeNamed(string name) =>
        Type.GetType(name, assembly => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(loaded => loaded.GetName().Name == assembly.Name) ??
            Assembly.Load(new AssemblyName(assembly.Name!)), null, throwOnError: false) ??
        throw new AndroidSavedStateException($"the saved state names a type this recorder does not have, {ShortName(name)}");

    private static string ShortName(string name) => name.Split(',')[0];

    /// <summary>Writes a state: the root, then every shared object it reached, each once.</summary>
    internal sealed class Writer(Func<AndroidLivePreviewFrame, string> picture)
    {
        private readonly Dictionary<Type, Dictionary<object, int>> numbers =
            Shared.ToDictionary(type => type, _ => new Dictionary<object, int>(ReferenceEqualityComparer.Instance));
        private readonly Dictionary<Type, List<object>> objects = Shared.ToDictionary(type => type, _ => new List<object>());

        public JsonObject Write(object root)
        {
            var written = new JsonObject { ["root"] = Value(root, root.GetType(), "the state") };
            var tables = Shared.ToDictionary(type => type, _ => new JsonArray());
            // Writing one object can reach more of any kind, so the tables are written until nothing new was reached.
            while (Shared.Any(type => objects[type].Count > tables[type].Count))
            {
                foreach (var type in Shared)
                {
                    for (var at = tables[type].Count; at < objects[type].Count; at++)
                    {
                        tables[type].Add(Fields(objects[type][at], $"{type.Name} {at}"));
                    }
                }
            }
            var all = new JsonObject();
            foreach (var type in Shared)
            {
                all[type.Name] = tables[type];
            }
            written["shared"] = all;
            return written;
        }

        private JsonObject Fields(object value, string where)
        {
            var type = value.GetType();
            var fields = new JsonObject();
            foreach (var (name, field) in AndroidSavedFields.Fields(type))
            {
                var at = $"{where}, {name}";
                if (value is AndroidLivePreviewFrame frame && field.FieldType == typeof(ReadOnlyMemory<byte>))
                {
                    fields[name] = picture(frame);
                    continue;
                }
                fields[name] = Value(field.GetValue(value), field.FieldType, at);
            }
            return fields;
        }

        private JsonNode? Value(object? value, Type declared, string where)
        {
            if (value is null)
            {
                return null;
            }
            var type = value.GetType();
            var plain = Nullable.GetUnderlyingType(declared) ?? declared;
            var node = Inner(value, type, where);
            // The type is said where the field's own type does not tell it, as a list held as a read-only list.
            return type == plain ? node : new JsonObject { ["$type"] = NameOf(type), ["value"] = node };
        }

        private JsonNode? Inner(object value, Type type, string where)
        {
            if (numbers.TryGetValue(type, out var known))
            {
                if (!known.TryGetValue(value, out var number))
                {
                    number = known[value] = objects[type].Count;
                    objects[type].Add(value);
                }
                return new JsonObject { ["$ref"] = number };
            }
            switch (value)
            {
                case string text: return JsonValue.Create(text);
                case bool flag: return JsonValue.Create(flag);
                case int number: return JsonValue.Create(number);
                case long number: return JsonValue.Create(number);
                case uint number: return JsonValue.Create(number);
                case ulong number: return JsonValue.Create(number.ToString(CultureInfo.InvariantCulture));
                case short number: return JsonValue.Create(number);
                case ushort number: return JsonValue.Create(number);
                case byte number: return JsonValue.Create(number);
                case sbyte number: return JsonValue.Create(number);
                case char letter: return JsonValue.Create(letter.ToString());
                case double number: return JsonValue.Create(number.ToString("R", CultureInfo.InvariantCulture));
                case float number: return JsonValue.Create(number.ToString("R", CultureInfo.InvariantCulture));
                case decimal number: return JsonValue.Create(number);
                case Enum named: return JsonValue.Create(named.ToString());
                case TimeSpan span: return JsonValue.Create(span.Ticks);
                case DateTime time: return JsonValue.Create(time.ToString("O", CultureInfo.InvariantCulture));
                case DateTimeOffset time: return JsonValue.Create(time.ToString("O", CultureInfo.InvariantCulture));
                case Guid id: return JsonValue.Create(id.ToString("N"));
                case byte[] bytes: return JsonValue.Create(Convert.ToBase64String(bytes));
                case ReadOnlyMemory<byte> memory: return JsonValue.Create(Convert.ToBase64String(memory.Span));
                case JsonElement element: return JsonValue.Create(element.GetRawText());
            }
            if (type.IsArray)
            {
                return Items((IEnumerable)value, type.GetElementType()!, where);
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() is var open)
            {
                var arguments = type.GetGenericArguments();
                if (open == typeof(List<>))
                {
                    return Items((IEnumerable)value, arguments[0], where);
                }
                if (open == typeof(HashSet<>))
                {
                    return Compared(Items((IEnumerable)value, arguments[0], where), type.GetProperty("Comparer")!.GetValue(value)!, arguments[0], where);
                }
                if (open == typeof(Dictionary<,>))
                {
                    var pairs = new JsonArray();
                    foreach (var entry in (IDictionary)value)
                    {
                        var pair = (DictionaryEntry)entry;
                        pairs.Add(new JsonArray(Value(pair.Key, arguments[0], $"{where}, a key"), Value(pair.Value, arguments[1], $"{where}, a value")));
                    }
                    return Compared(pairs, type.GetProperty("Comparer")!.GetValue(value)!, arguments[0], where);
                }
            }
            if (View(type) is ({ } shows, { } property))
            {
                return new JsonObject { ["shows"] = Value(property.GetValue(value), shows, $"{where}, what it shows") };
            }
            if (typeof(Delegate).IsAssignableFrom(type))
            {
                throw new NotSupportedException($"{where} holds a delegate, which cannot be saved.");
            }
            if (!Walked(type))
            {
                throw new NotSupportedException($"{where} holds a {type.Name}, which the saved state cannot hold.");
            }
            return Fields(value, where);
        }

        private JsonArray Items(IEnumerable items, Type element, string where)
        {
            var list = new JsonArray();
            var at = 0;
            foreach (var item in items)
            {
                list.Add(Value(item, element, $"{where}, item {at++}"));
            }
            return list;
        }

        private static JsonNode Compared(JsonArray items, object comparer, Type key, string where) =>
            ComparerName(comparer, key) is { } name ? new JsonObject { ["comparer"] = name, ["items"] = items } :
                ReferenceEquals(comparer, DefaultComparer(key)) || comparer.Equals(DefaultComparer(key)) ? items :
                throw new NotSupportedException($"{where} compares its keys in a way the saved state cannot hold.");
    }

    private static object DefaultComparer(Type key) =>
        typeof(EqualityComparer<>).MakeGenericType(key).GetProperty("Default")!.GetValue(null)!;

    private static string? ComparerName(object comparer, Type key) => key != typeof(string) ? null :
        ReferenceEquals(comparer, StringComparer.Ordinal) ? "ordinal" :
        ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase) ? "ordinal, ignoring case" :
        ReferenceEquals(comparer, StringComparer.InvariantCultureIgnoreCase) ? "invariant culture, ignoring case" : null;

    private static object? ComparerNamed(string name) => name switch
    {
        "ordinal" => StringComparer.Ordinal,
        "ordinal, ignoring case" => StringComparer.OrdinalIgnoreCase,
        "invariant culture, ignoring case" => StringComparer.InvariantCultureIgnoreCase,
        _ => throw new AndroidSavedStateException($"the saved state names a way of comparing keys this recorder does not have, {name}")
    };

    /// <summary>
    /// Reads a state written by <see cref="Writer"/>. Each object is made with its own constructor where one fits what was
    /// saved, so a field a later recorder added starts as that recorder starts it; an object no constructor fits is made
    /// empty, and then a field the save does not hold is refused, never filled in. A field the save holds that this
    /// recorder no longer has is not read.
    /// </summary>
    internal sealed class Reader
    {
        private readonly Func<string, ReadOnlyMemory<byte>> picture;
        private readonly Dictionary<Type, object[]> shared = [];
        private readonly Dictionary<Type, JsonArray> tables = [];
        private readonly Dictionary<Type, bool[]> built = [];

        public Reader(JsonObject saved, Func<string, ReadOnlyMemory<byte>> picture)
        {
            this.picture = picture;
            var all = saved["shared"] as JsonObject ?? throw new AndroidSavedStateException("the saved state has no shared objects");
            foreach (var type in Shared)
            {
                tables[type] = all[type.Name] as JsonArray ?? throw new AndroidSavedStateException($"the saved state has no table of {type.Name}");
            }
            // Made first, filled after, so what refers to one finds it whichever is read first.
            foreach (var type in Shared)
            {
                var made = new object[tables[type].Count];
                var constructed = new bool[made.Length];
                shared[type] = made;
                built[type] = constructed;
                for (var at = 0; at < made.Length; at++)
                {
                    (made[at], constructed[at]) = Make(type, Object(tables[type][at], $"{type.Name} {at}"), $"{type.Name} {at}");
                }
            }
            foreach (var type in Shared)
            {
                for (var at = 0; at < shared[type].Length; at++)
                {
                    Fill(shared[type][at], Object(tables[type][at], $"{type.Name} {at}"), $"{type.Name} {at}", built[type][at]);
                }
            }
            Root = saved["root"];
        }

        private JsonNode? Root { get; }

        /// <summary>Every shared object of a kind read.</summary>
        public IEnumerable<T> All<T>() => shared[typeof(T)].Cast<T>();

        public T Read<T>() => (T)(Value(Root, typeof(T), "the state") ?? throw new AndroidSavedStateException("the saved state is empty"));

        private static JsonObject Object(JsonNode? node, string where) =>
            node as JsonObject ?? throw new AndroidSavedStateException($"{where} is not an object in the saved state");

        private object? Value(JsonNode? node, Type declared, string where)
        {
            if (node is null)
            {
                return declared.IsValueType && Nullable.GetUnderlyingType(declared) is null ?
                    throw new AndroidSavedStateException($"{where} has no value in the saved state") : null;
            }
            var type = Nullable.GetUnderlyingType(declared) ?? declared;
            if (node is JsonObject typed && typed["$type"] is JsonValue name)
            {
                type = TypeNamed(name.GetValue<string>());
                if (!declared.IsAssignableFrom(type) && Nullable.GetUnderlyingType(declared) != type)
                {
                    throw new AndroidSavedStateException($"{where} holds a {type.Name}, where this recorder holds a {declared.Name}");
                }
                node = typed["value"];
                if (node is null)
                {
                    return null;
                }
            }
            try
            {
                return Inner(node, type, where);
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or OverflowException or ArgumentException)
            {
                throw new AndroidSavedStateException($"{where} could not be read as a {type.Name}: {ex.Message}");
            }
        }

        private object? Inner(JsonNode node, Type type, string where)
        {
            if (shared.TryGetValue(type, out var made))
            {
                var number = Object(node, where)["$ref"]?.GetValue<int>() ??
                    throw new AndroidSavedStateException($"{where} should refer to a {type.Name} and does not");
                return number >= 0 && number < made.Length && made[number] is { } found ? found :
                    throw new AndroidSavedStateException($"{where} refers to {type.Name} {number}, which the saved state does not hold");
            }
            if (type == typeof(string)) return node.GetValue<string>();
            if (type == typeof(bool)) return node.GetValue<bool>();
            if (type == typeof(int)) return node.GetValue<int>();
            if (type == typeof(long)) return node.GetValue<long>();
            if (type == typeof(uint)) return node.GetValue<uint>();
            if (type == typeof(ulong)) return ulong.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture);
            if (type == typeof(short)) return node.GetValue<short>();
            if (type == typeof(ushort)) return node.GetValue<ushort>();
            if (type == typeof(byte)) return node.GetValue<byte>();
            if (type == typeof(sbyte)) return node.GetValue<sbyte>();
            if (type == typeof(char)) return node.GetValue<string>().Single();
            if (type == typeof(double)) return double.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture);
            if (type == typeof(float)) return float.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture);
            if (type == typeof(decimal)) return node.GetValue<decimal>();
            if (type.IsEnum)
            {
                return Enum.TryParse(type, node.GetValue<string>(), out var named) && named is not null ? named :
                    throw new AndroidSavedStateException($"{where} is {node.GetValue<string>()}, which is not a {type.Name} this recorder has");
            }
            if (type == typeof(TimeSpan)) return TimeSpan.FromTicks(node.GetValue<long>());
            if (type == typeof(DateTime)) return DateTime.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            if (type == typeof(DateTimeOffset)) return DateTimeOffset.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            if (type == typeof(Guid)) return Guid.ParseExact(node.GetValue<string>(), "N");
            if (type == typeof(byte[])) return Convert.FromBase64String(node.GetValue<string>());
            if (type == typeof(ReadOnlyMemory<byte>)) return new ReadOnlyMemory<byte>(Convert.FromBase64String(node.GetValue<string>()));
            if (type == typeof(JsonElement))
            {
                using var document = JsonDocument.Parse(node.GetValue<string>());
                return document.RootElement.Clone();
            }
            if (type.IsArray)
            {
                var element = type.GetElementType()!;
                var items = Items(node, element, where);
                var array = Array.CreateInstance(element, items.Count);
                for (var at = 0; at < items.Count; at++)
                {
                    array.SetValue(items[at], at);
                }
                return array;
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() is var open && (open == typeof(List<>) || open == typeof(HashSet<>) ||
                open == typeof(Dictionary<,>)))
            {
                var arguments = type.GetGenericArguments();
                var (items, comparer) = node is JsonObject compared ?
                    (compared["items"] as JsonArray ?? throw new AndroidSavedStateException($"{where} has no items in the saved state"),
                        ComparerNamed(compared["comparer"]?.GetValue<string>() ?? "")) :
                    (node as JsonArray ?? throw new AndroidSavedStateException($"{where} is not a list in the saved state"), null);
                if (open == typeof(Dictionary<,>))
                {
                    var dictionary = (IDictionary)(comparer is null ? Activator.CreateInstance(type)! : Activator.CreateInstance(type, comparer)!);
                    var at = 0;
                    foreach (var entry in items)
                    {
                        var pair = entry as JsonArray is { Count: 2 } two ? two :
                            throw new AndroidSavedStateException($"{where}, entry {at}, is not a key and a value");
                        var key = Value(pair[0], arguments[0], $"{where}, key {at}") ??
                            throw new AndroidSavedStateException($"{where}, key {at}, is empty");
                        dictionary.Add(key, Value(pair[1], arguments[1], $"{where}, value {at}"));
                        at++;
                    }
                    return dictionary;
                }
                var collection = comparer is null ? Activator.CreateInstance(type)! : Activator.CreateInstance(type, comparer)!;
                var add = type.GetMethod("Add")!;
                foreach (var item in Items(items, arguments[0], where))
                {
                    add.Invoke(collection, [item]);
                }
                return collection;
            }
            if (View(type) is ({ } shows, _))
            {
                var shown = Value(Object(node, where)["shows"], shows, $"{where}, what it shows") ??
                    throw new AndroidSavedStateException($"{where} shows nothing in the saved state");
                return Activator.CreateInstance(type, shown)!;
            }
            if (!Walked(type) || type.IsAbstract || type.IsInterface)
            {
                throw new AndroidSavedStateException($"{where} is a {type.Name}, which the saved state cannot hold");
            }
            var fields = Object(node, where);
            var (value, constructed) = Make(type, fields, where);
            return Fill(value, fields, where, constructed);
        }

        private List<object?> Items(JsonNode node, Type element, string where)
        {
            var list = node as JsonArray ?? throw new AndroidSavedStateException($"{where} is not a list in the saved state");
            return list.Select((item, at) => Value(item, element, $"{where}, item {at}")).ToList();
        }

        /// <summary>
        /// The constructor whose every parameter is a field the save holds, by the name of the property or parameter the
        /// field is for: the one with the most parameters. A record's own constructor, or a screen's, fits this way.
        /// </summary>
        private static ConstructorInfo? Constructor(Type type, JsonObject? fields)
        {
            var named = AndroidSavedFields.Fields(type).ToDictionary(entry => Plain(entry.Field.Name), entry => entry, StringComparer.OrdinalIgnoreCase);
            return type.GetConstructors(Instance).Where(constructor => constructor.GetParameters() is { Length: > 0 } parameters &&
                    parameters.All(parameter => named.TryGetValue(parameter.Name ?? "", out var field) &&
                        parameter.ParameterType.IsAssignableFrom(field.Field.FieldType) && (fields is null || fields.ContainsKey(field.Name))))
                .OrderByDescending(constructor => constructor.GetParameters().Length).FirstOrDefault();
        }

        /// <summary>The property or parameter a field is for: "&lt;Name&gt;k__BackingField" and "&lt;name&gt;P" are both "name".</summary>
        internal static string Plain(string field) =>
            field.StartsWith('<') && field.IndexOf('>') is var end and > 1 ? field[1..end] : field.TrimStart('_');

        private (object Value, bool Constructed) Make(Type type, JsonObject fields, string where)
        {
            if (type.GetConstructor(Instance, Type.EmptyTypes) is { } empty)
            {
                return (empty.Invoke(null), true);
            }
            if (type.IsValueType)
            {
                return (Activator.CreateInstance(type)!, type.IsGenericType);
            }
            if (Constructor(type, fields) is { } constructor)
            {
                var named = AndroidSavedFields.Fields(type).ToDictionary(entry => Plain(entry.Field.Name), entry => entry, StringComparer.OrdinalIgnoreCase);
                var values = constructor.GetParameters().Select(parameter =>
                {
                    var field = named[parameter.Name!];
                    if (type == typeof(AndroidLivePreviewFrame) && field.Field.FieldType == typeof(ReadOnlyMemory<byte>))
                    {
                        return picture(fields[field.Name]!.GetValue<string>());
                    }
                    return Value(fields[field.Name], field.Field.FieldType, $"{where}, {field.Name}");
                }).ToArray();
                return (constructor.Invoke(values), true);
            }
            return (RuntimeHelpers.GetUninitializedObject(type), false);
        }

        private object Fill(object value, JsonObject fields, string where, bool made)
        {
            foreach (var (name, field) in AndroidSavedFields.Fields(value.GetType()))
            {
                if (!fields.TryGetPropertyValue(name, out var saved))
                {
                    if (!made)
                    {
                        throw new AndroidSavedStateException($"{where} has no {Plain(name)} in the saved state, and this recorder cannot start one");
                    }
                    continue;
                }
                var read = value is AndroidLivePreviewFrame && field.FieldType == typeof(ReadOnlyMemory<byte>) ?
                    picture(saved!.GetValue<string>()) : Value(saved, field.FieldType, $"{where}, {Plain(name)}");
                field.SetValue(value, read);
            }
            return value;
        }
    }
}

/// <summary>Why a saved exploration state could not be read; it is refused, never repaired.</summary>
public sealed class AndroidSavedStateException(string reason) : Exception(reason);
