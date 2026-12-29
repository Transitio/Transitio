using System.Collections.Immutable;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
 
namespace Transitio.Assertions;
 
/// <summary>
/// Structural comparison behind <c>BeEquivalentTo</c>. Driven by the expected object's public readable
/// properties and fields; leaf types (primitives, strings, enums, dates, ...) compare with <c>Equals</c>.
/// </summary>
internal sealed class EquivalencyComparer
{
    private const int MaxReported = 20;
 
    private static readonly HashSet<Type> LeafTypes = new()
    {
        typeof(string), typeof(decimal), typeof(Guid), typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan),
        typeof(DateOnly), typeof(TimeOnly), typeof(Uri), typeof(Version), typeof(Half), typeof(Int128), typeof(UInt128),
        typeof(System.Numerics.BigInteger), typeof(System.Net.IPAddress),
    };
 
    /// <summary>Prefix of a difference that means "could not be decided" (depth limit, unreadable member), not "different".</summary>
    internal const string InconclusivePrefix = "(inconclusive) ";
 
    private static readonly ConcurrentDictionary<Type, TypeMembers> MembersCache = new();
 
    private readonly EquivalencyOptions _options;
    private readonly bool _transparentRootIndex;
    private bool _probing;
    private readonly HashSet<(object, object)> _active = new(PairComparer.Instance);
 
    private EquivalencyComparer(EquivalencyOptions options, bool transparentRootIndex)
    {
        _options = options;
        _transparentRootIndex = transparentRootIndex;
    }
 
    /// <summary>Returns every difference (empty when equivalent).</summary>
    /// <param name="collectionOverload">When true the root is a collection and exclusion paths are relative to an element.</param>
    public static IReadOnlyList<string> Compare(object? actual, object? expected, EquivalencyOptions options, bool collectionOverload)
    {
        var comparer = new EquivalencyComparer(options, collectionOverload);
        var differences = new List<string>();
        comparer.Compare(actual, expected, Path.Root, 0, differences);
        return differences;
    }
 
    /// <summary>Builds the shared failure message.</summary>
    public static string FailureMessage(string subjectKind, object? expected, IReadOnlyList<string> differences, string reason)
    {
        var builder = new StringBuilder();
        builder.Append("Expected ").Append(subjectKind).Append(" to be equivalent to ").Append(Formatter.Format(expected))
            .Append(reason).Append(", but found ").Append(differences.Count)
            .Append(differences.Count == 1 ? " difference:" : " differences:");
 
        foreach (var difference in differences.Take(MaxReported))
            builder.Append("\n- ").Append(difference.StartsWith(InconclusivePrefix, StringComparison.Ordinal) ? difference.Substring(InconclusivePrefix.Length) : difference);
 
        if (differences.Count > MaxReported)
            builder.Append("\n- ... and ").Append(differences.Count - MaxReported).Append(" more");
 
        return builder.ToString();
    }
 
    // A path is only turned into text when a difference is reported or an exclusion must be checked, so the
    // many throw-away comparisons made while matching collection items cost no string work.
    private sealed class Path
    {
        public static readonly Path Root = new(null, "", -1, false, isIndex: false);
 
        private readonly Path? _parent;
        private readonly string? _label;
        private readonly int _index;
        private readonly bool _transparent;
        private readonly bool _isIndex;
        private string? _display;
        private string? _pattern;
 
        private Path(Path? parent, string? label, int index, bool transparent, bool isIndex)
        {
            _parent = parent;
            _label = label;
            _index = index;
            _transparent = transparent;
            _isIndex = isIndex;
        }
 
        public string Describe => Display.Length == 0 ? "value" : Display;
 
        public string Display => _display ??= BuildDisplay();
 
        public string Pattern => _pattern ??= BuildPattern();
 
        public Path Member(string name) => new(this, name, -1, false, isIndex: false);
 
        public Path Index(int index, bool transparent) => new(this, null, index, transparent, isIndex: true);
 
        public Path Key(string key) => new(this, key, -1, false, isIndex: true);
 
        private string Label => _label ?? _index.ToString(CultureInfo.InvariantCulture);
 
        private string BuildDisplay()
        {
            if (_parent == null)
                return "";
            if (_isIndex)
                return $"{_parent.Display}[{Label}]";
            return _parent.Display.Length == 0 ? Label : $"{_parent.Display}.{Label}";
        }
 
        private string BuildPattern()
        {
            if (_parent == null)
                return "";
            if (_isIndex)
                return _transparent ? _parent.Pattern : _parent.Pattern + "[]";
            return _parent.Pattern.Length == 0 ? Label : $"{_parent.Pattern}.{Label}";
        }
    }
 
    private void Compare(object? actual, object? expected, Path path, int depth, List<string> differences)
    {
        // While probing whether two items match, the first difference decides: don't look further.
        if (Settled(differences))
            return;
 
        if (_options.ExcludedPaths.Count > 0 && _options.ExcludedPaths.Contains(path.Pattern))
            return;
 
        if (expected is null)
        {
            if (actual is not null)
                Report(differences, path, expected, actual);
            return;
        }
 
        if (actual is null)
        {
            Report(differences, path, expected, actual);
            return;
        }
 
        if (TryNormalizeMemory(ref actual, ref expected))
        {
            // ReadOnlyMemory<T>/Memory<T> expose their content only through a ref struct: compare the elements.
        }
 
        var expectedType = expected.GetType();
        if (actual.GetType() == expectedType)
        {
            // default(T) of a struct that cannot be inspected (default ImmutableArray, JsonElement, ...): two defaults
            // are equal, a default against anything else is a difference.
            var expectedDefault = IsDefaultStruct(expected);
            var actualDefault = IsDefaultStruct(actual);
            if (expectedDefault || actualDefault)
            {
                if (expectedDefault != actualDefault)
                    Report(differences, path, expected, actual);
                return;
            }
        }
 
        if (TryCompareOpaque(actual, expected, out var opaqueEqual))
        {
            if (!opaqueEqual)
                Report(differences, path, expected, actual);
            return;
        }
 
        if (IsLeaf(expectedType))
        {
            var equal = expected is string expectedText && actual is string actualText
                ? string.Equals(actualText, expectedText, _options.StringComparison)
                : Equals(actual, expected);
 
            if (!equal)
                Report(differences, path, expected, actual);
            return;
        }
 
        if (depth >= _options.MaxDepth)
        {
            differences.Add($"{InconclusivePrefix}{path.Describe}: the maximum comparison depth of {_options.MaxDepth} was reached (raise it with WithMaxDepth)");
            return;
        }
 
        var tracked = !expectedType.IsValueType && !actual.GetType().IsValueType;
        if (tracked && !_active.Add((actual, expected)))
            return;   // already comparing this very pair higher up: a cycle, treated as equal
 
        try
        {
            if (TryReadDictionary(expected, out var expectedEntries))
                CompareDictionaries(actual, expectedEntries, path, depth, differences);
            else if (expected is IEnumerable expectedItems)
                CompareCollections(actual, expectedItems, path, depth, differences);
            else
                CompareMembers(actual, expected, expectedType, path, depth, differences);
        }
        finally
        {
            if (tracked)
                _active.Remove((actual, expected));
        }
    }
 
    // While probing whether two items match, a conclusive difference decides; an inconclusive one (depth limit,
    // unreadable member) does not, because a later member may still differ for certain.
    private bool Settled(List<string> differences)
        => _probing && differences.Any(d => !d.StartsWith(InconclusivePrefix, StringComparison.Ordinal));
 
    // default(T) of the few struct types whose content cannot be inspected (enumerating or reading them throws).
    // No user-defined Equals is involved: it may assume initialized content or compare only a key.
    private static bool IsDefaultStruct(object value)
    {
        if (value is JsonElement element)
            return element.ValueKind == JsonValueKind.Undefined;
 
        var type = value.GetType();
        if (!type.IsGenericType)
            return false;
 
        var definition = type.GetGenericTypeDefinition();
        if (definition == typeof(ImmutableArray<>))
            return (bool)type.GetProperty("IsDefault")!.GetValue(value)!;
        if (definition == typeof(ArraySegment<>))
            return type.GetProperty("Array")!.GetValue(value) == null;
 
        return false;
    }
 
    // Types whose content is not in public properties (so a member-wise comparison would call anything equal).
    private static bool TryCompareOpaque(object actual, object expected, out bool equal)
    {
        switch (expected)
        {
            case JsonElement expectedElement when actual is JsonElement actualElement:
                try { equal = JsonElement.DeepEquals(actualElement, expectedElement); }
                catch (InvalidOperationException) { equal = false; }   // one side is default(JsonElement)
                return true;
            case JsonNode expectedNode when actual is JsonNode actualNode:
                equal = JsonNode.DeepEquals(actualNode, expectedNode);
                return true;
            case StringBuilder expectedText when actual is StringBuilder actualText:
                equal = string.Equals(actualText.ToString(), expectedText.ToString(), StringComparison.Ordinal);
                return true;
            case Regex expectedRegex when actual is Regex actualRegex:
                equal = expectedRegex.ToString() == actualRegex.ToString() && expectedRegex.Options == actualRegex.Options;
                return true;
        }
 
        equal = false;
        return false;
    }
 
    private static bool TryNormalizeMemory(ref object actual, ref object expected)
    {
        if (!IsMemory(expected.GetType()) || !IsMemory(actual.GetType()))
            return false;
 
        expected = ToArrayOf(expected);
        actual = ToArrayOf(actual);
        return true;
    }
 
    private static bool IsMemory(Type type)
        => type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Memory<>) || type.GetGenericTypeDefinition() == typeof(ReadOnlyMemory<>));
 
    private static object ToArrayOf(object memory) => memory.GetType().GetMethod("ToArray", Type.EmptyTypes)!.Invoke(memory, null)!;
 
    private static void Report(List<string> differences, Path path, object? expected, object? actual)
    {
        var expectedText = Formatter.Format(expected);
        var actualText = Formatter.Format(actual);
 
        // Two values that print the same (1 vs 1L, DateTimes a millisecond apart) need more to tell them apart.
        if (expected is not null && actual is not null && expectedText == actualText)
        {
            if (expected.GetType() != actual.GetType())
            {
                expectedText += $" ({expected.GetType().Name})";
                actualText += $" ({actual.GetType().Name})";
            }
            else if (expected is IFormattable expectedFormattable && actual is IFormattable actualFormattable)
            {
                try
                {
                    expectedText = expectedFormattable.ToString("O", CultureInfo.InvariantCulture);
                    actualText = actualFormattable.ToString("O", CultureInfo.InvariantCulture);
                }
                catch (FormatException)
                {
                    // no round-trip format: keep the default text
                }
            }
        }
 
        differences.Add($"{path.Describe}: expected {expectedText}, found {actualText}");
    }
 
    private static bool IsLeaf(Type type)
        => type.IsPrimitive || type.IsEnum || LeafTypes.Contains(type) || typeof(Type).IsAssignableFrom(type) || typeof(Delegate).IsAssignableFrom(type);
 
    // ---- members
 
    private void CompareMembers(object actual, object expected, Type expectedType, Path path, int depth, List<string> differences)
    {
        var expectedMembers = GetMembers(expectedType);
        if (expectedMembers.Ordered.Count == 0)
        {
            // Nothing public to compare (an opaque type): fall back to Equals.
            if (!Equals(actual, expected))
                Report(differences, path, expected, actual);
            return;
        }
 
        var actualMembers = GetMembers(actual.GetType());
        foreach (var member in expectedMembers.Ordered)
        {
            if (Settled(differences))
                return;
 
            var memberPath = path.Member(member.Name);
            if (_options.ExcludedPaths.Count > 0 && _options.ExcludedPaths.Contains(memberPath.Pattern))
                continue;
 
            if (!actualMembers.ByName.TryGetValue(member.Name, out var actualMember))
            {
                differences.Add($"{memberPath.Describe}: the member does not exist on {Formatter.Format(actual.GetType())}");
                continue;
            }
 
            if (!TryRead(member, expected, out var expectedValue, out var expectedError))
            {
                differences.Add($"{InconclusivePrefix}{memberPath.Describe}: reading the expected value {expectedError}");
                continue;
            }
 
            if (!TryRead(actualMember, actual, out var actualValue, out var actualError))
            {
                differences.Add($"{InconclusivePrefix}{memberPath.Describe}: reading the actual value {actualError}");
                continue;
            }
 
            Compare(actualValue, expectedValue, memberPath, depth + 1, differences);
        }
    }
 
    private static bool TryRead(Member member, object target, out object? value, out string? error)
    {
        try
        {
            value = member.Read(target);
            error = null;
            return true;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            value = null;
            error = $"threw {ex.InnerException.GetType().Name}: {ex.InnerException.Message}";
            return false;
        }
    }
 
    private sealed record Member(string Name, Func<object, object?> Read);
 
    private sealed class TypeMembers
    {
        public List<Member> Ordered { get; } = new();
        public Dictionary<string, Member> ByName { get; } = new(StringComparer.Ordinal);
    }
 
    private static TypeMembers GetMembers(Type type) => MembersCache.GetOrAdd(type, static t =>
    {
        var result = new TypeMembers();
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
 
        foreach (var property in t.GetProperties(flags))
        {
            if (property.GetIndexParameters().Length != 0 || property.GetMethod is not { IsPublic: true } || property.PropertyType.IsByRefLike)
                continue;
 
            AddMember(result, new Member(property.Name, target => property.GetValue(target)));
        }
 
        foreach (var field in t.GetFields(flags))
        {
            if (field.FieldType.IsByRefLike)
                continue;
 
            AddMember(result, new Member(field.Name, target => field.GetValue(target)));
        }
 
        return result;
    });
 
    private static void AddMember(TypeMembers members, Member member)
    {
        if (members.ByName.TryAdd(member.Name, member))
            members.Ordered.Add(member);
    }
 
    // ---- dictionaries
 
    private static bool TryReadDictionary(object value, out List<KeyValuePair<object, object?>> entries)
    {
        entries = new List<KeyValuePair<object, object?>>();
 
        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
                entries.Add(new(entry.Key, entry.Value));
            return true;
        }
 
        var contracts = value.GetType().GetInterfaces();
 
        // A sequence of KeyValuePair is a sequence (duplicates allowed), not a dictionary: only a type that also
        // declares the dictionary contract is compared by key.
        if (!contracts.Any(c => c.IsGenericType && c.GetGenericTypeDefinition() is var d && (d == typeof(IDictionary<,>) || d == typeof(IReadOnlyDictionary<,>))))
            return false;
 
        foreach (var contract in contracts)
        {
            if (!contract.IsGenericType || contract.GetGenericTypeDefinition() != typeof(IEnumerable<>))
                continue;
 
            var element = contract.GetGenericArguments()[0];
            if (!element.IsGenericType || element.GetGenericTypeDefinition() != typeof(KeyValuePair<,>))
                continue;
 
            var key = element.GetProperty("Key")!;
            var val = element.GetProperty("Value")!;
            foreach (var item in (IEnumerable)value)
                entries.Add(new(key.GetValue(item)!, val.GetValue(item)));
            return true;
        }
 
        return false;
    }
 
    private void CompareDictionaries(object actual, List<KeyValuePair<object, object?>> expectedEntries, Path path, int depth, List<string> differences)
    {
        if (!TryReadDictionary(actual, out var actualEntries))
        {
            differences.Add($"{path.Describe}: expected a dictionary, found {Formatter.Format(actual.GetType())}");
            return;
        }
 
        var actualByKey = new Dictionary<object, object?>();
        foreach (var entry in actualEntries)
            actualByKey[entry.Key] = entry.Value;
 
        var expectedKeys = new HashSet<object>();
        foreach (var entry in expectedEntries)
        {
            if (Settled(differences))
                return;
 
            expectedKeys.Add(entry.Key);
            var entryPath = path.Key(Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? "");
 
            if (!actualByKey.TryGetValue(entry.Key, out var actualValue))
            {
                if (!Excluded(entryPath))
                    differences.Add($"{entryPath.Describe}: the key {Formatter.Format(entry.Key)} is missing");
                continue;
            }
 
            Compare(actualValue, entry.Value, entryPath, depth + 1, differences);
        }
 
        foreach (var key in actualByKey.Keys)
        {
            if (expectedKeys.Contains(key))
                continue;
 
            if (Excluded(path.Key(Convert.ToString(key, CultureInfo.InvariantCulture) ?? "")))
                continue;
 
            differences.Add($"{path.Describe}: found the unexpected key {Formatter.Format(key)}");
        }
    }
 
    private bool Excluded(Path path) => _options.ExcludedPaths.Count > 0 && _options.ExcludedPaths.Contains(path.Pattern);
 
    // ---- collections
 
    private void CompareCollections(object actual, IEnumerable expectedItems, Path path, int depth, List<string> differences)
    {
        if (actual is string || actual is not IEnumerable actualItems)
        {
            differences.Add($"{path.Describe}: expected a collection, found {Formatter.Format(actual)}");
            return;
        }
 
        List<object?> expectedList, actualList;
        try
        {
            expectedList = expectedItems.Cast<object?>().ToList();
            actualList = actualItems.Cast<object?>().ToList();
        }
        catch (InvalidOperationException ex)
        {
            // e.g. default(ImmutableArray<T>) on one side only.
            differences.Add($"{InconclusivePrefix}{path.Describe}: enumerating the collection failed ({ex.Message})");
            return;
        }
 
        if (expectedList.Count != actualList.Count)
        {
            differences.Add($"{path.Describe}: expected {expectedList.Count} item(s) {Formatter.Format(expectedList)}, found {actualList.Count} {Formatter.Format(actualList)}");
            return;
        }
 
        var transparent = _transparentRootIndex && depth == 0;
 
        if (_options.StrictOrdering)
        {
            for (var i = 0; i < expectedList.Count && !(Settled(differences)); i++)
                Compare(actualList[i], expectedList[i], path.Index(i, transparent), depth + 1, differences);
            return;
        }
 
        CompareUnordered(actualList, expectedList, path, depth, transparent, differences);
    }
 
    // Order-insensitive: find a perfect matching between expected and actual items (an item may match several
    // candidates when the expectation is partial, so a greedy pick could fail where a matching exists).
    // Every probe result is remembered (match, difference or inconclusive), so repeated augmenting searches never
    // compare the same pair twice.
    private void CompareUnordered(List<object?> actual, List<object?> expected, Path path, int depth, bool transparent, List<string> differences)
    {
        var count = expected.Count;
        const sbyte Match = 1, Differs = -1, Inconclusive = 2;
        var rows = new sbyte[]?[count];   // one row per expected item, allocated on first probe
        var anyInconclusive = false;
 
        sbyte Probe(int e, int a)
        {
            var row = rows[e] ??= new sbyte[count];
            if (row[a] != 0)
                return row[a];
 
            var scratch = new List<string>();
            var wasProbing = _probing;
            _probing = true;
            try { Compare(actual[a], expected[e], path.Index(e, transparent), depth + 1, scratch); }
            finally { _probing = wasProbing; }
 
            var state = scratch.Count == 0 ? Match
                : scratch.All(d => d.StartsWith(InconclusivePrefix, StringComparison.Ordinal)) ? Inconclusive
                : Differs;
            if (state == Inconclusive)
                anyInconclusive = true;
 
            row[a] = state;
            return state;
        }
 
        int[] matchOfActual = null!;
        List<int> unmatchedExpected = null!;
 
        void RunMatching(bool allowInconclusive)
        {
            bool Matches(int e, int a)
            {
                var state = Probe(e, a);
                return state == Match || (allowInconclusive && state == Inconclusive);
            }
 
            matchOfActual = new int[count];
            Array.Fill(matchOfActual, -1);
            var assigned = new bool[count];
 
            // Fast path: items that already line up.
            for (var i = 0; i < count; i++)
            {
                if (Matches(i, i))
                {
                    matchOfActual[i] = i;
                    assigned[i] = true;
                }
            }
 
            var visited = new bool[count];
 
            bool TryAssign(int e)
            {
                // A free candidate first: it ends the search without displacing anyone.
                for (var k = 0; k < count; k++)
                {
                    var a = (e + k) % count;
                    if (matchOfActual[a] != -1 || visited[a] || !Matches(e, a))
                        continue;
 
                    visited[a] = true;
                    matchOfActual[a] = e;
                    return true;
                }
 
                for (var k = 0; k < count; k++)
                {
                    var a = (e + k) % count;
                    if (visited[a] || matchOfActual[a] == -1 || !Matches(e, a))
                        continue;
 
                    visited[a] = true;
                    if (TryAssign(matchOfActual[a]))
                    {
                        matchOfActual[a] = e;
                        return true;
                    }
                }
 
                return false;
            }
 
            unmatchedExpected = new List<int>();
            for (var e = 0; e < count; e++)
            {
                if (assigned[e])
                    continue;
 
                Array.Clear(visited);
                if (!TryAssign(e))
                    unmatchedExpected.Add(e);
            }
        }
 
        RunMatching(allowInconclusive: false);
        if (unmatchedExpected.Count == 0)
            return;
 
        // Pairs that could not be decided (depth limit, unreadable member) may be the ones that match: if a
        // matching exists with them allowed, the verdict is "cannot decide", not a difference.
        if (anyInconclusive)
        {
            var strictMatch = matchOfActual;
            var strictUnmatched = unmatchedExpected;
            RunMatching(allowInconclusive: true);
            if (unmatchedExpected.Count == 0)
            {
                differences.Add($"{InconclusivePrefix}{path.Describe}: some items could not be compared (maximum depth reached or an unreadable member), so equivalence cannot be decided");
                return;
            }
 
            matchOfActual = strictMatch;
            unmatchedExpected = strictUnmatched;
        }
 
        // A probe only needs to know that the collections differ.
        if (_probing)
        {
            differences.Add($"{path.Describe}: the items do not match");
            return;
        }
 
        // Pair what is left over in order and report how each pair really differs.
        var unmatchedActual = Enumerable.Range(0, count).Where(a => matchOfActual[a] == -1).ToList();
        for (var k = 0; k < unmatchedExpected.Count; k++)
        {
            var e = unmatchedExpected[k];
            Compare(actual[unmatchedActual[k]], expected[e], path.Index(e, transparent), depth + 1, differences);
        }
    }
 
    private sealed class PairComparer : IEqualityComparer<(object, object)>
    {
        public static readonly PairComparer Instance = new();
 
        public bool Equals((object, object) x, (object, object) y)
            => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);
 
        public int GetHashCode((object, object) obj)
            => HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Item1), RuntimeHelpers.GetHashCode(obj.Item2));
    }
}