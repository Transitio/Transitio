using Transitio.Assertions;
 
namespace BasicSample.AssertionsFeatures;
 
// ============================================================================
// Support types used only by the Transitio.Assertions feature demo.
// ============================================================================
 
public interface IShape
{
}
 
public sealed class Circle : IShape
{
}
 
public sealed class Square : IShape
{
}
 
// Mirrors the docs' own narrative examples (Withdraw/Ping/SaveAsync) so the demo reads the same
// way the documentation does.
public sealed class Account
{
    public void Withdraw(decimal amount)
    {
        if (amount < 0)
            throw new ArgumentException("Amount must not be negative.", nameof(amount));
    }
 
    public void Ping()
    {
        // No-op: used to demonstrate NotThrow().
    }
 
    public Task SaveAsync(object? entity)
    {
        if (entity == null)
            throw new ArgumentNullException(nameof(entity));
        return Task.CompletedTask;
    }
 
    public void Reconcile()
        => throw new InvalidOperationException("Reconcile failed.", new TimeoutException("Ledger service timed out."));
}
 
// A custom IComparable<T> struct - exercises the generic Should<T>() fallback added to
// Transitio.Assertions alongside this demo, since docs/assertions.md documents ordering/range
// assertions for "any other struct that is IComparable<T>", not just the built-in DateTime/
// DateTimeOffset/TimeSpan/char types.
public readonly struct Money : IComparable<Money>
{
    public Money(decimal amount) => Amount = amount;
    public decimal Amount { get; }
    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);
}
 
public record Point(int X, int Y);
 
public class Address { public string? City { get; set; } public string? Zip { get; set; } }
 
public class OrderLine { public string? Sku { get; set; } public int Quantity { get; set; } }
 
public class Order
{
    public int Id { get; set; }
    public string? Customer { get; set; }
    public Address? Shipping { get; set; }
    public List<OrderLine> Lines { get; set; } = new();
}
 
[Flags]
public enum Permissions { None = 0, Read = 1, Write = 2, Admin = 4 }
 
public static class AssertionsFeaturesDemo
{
    public static void Run()
    {
        Console.WriteLine("=== Transitio.Assertions features ===");
 
        // 1. Entry point, chaining, and the "because" reason.
        5.Should().Be(5).And.NotBe(6);
        try
        {
            var total = -1;
            total.Should().BeGreaterThan(0, "an order always has a positive total");
        }
        catch (AssertionException ex)
        {
            Console.WriteLine($"Failure message includes the 'because' reason: {ex.Message}");
        }
 
        // 2. Objects: equality, nullability, type.
        var pointA = new Point(1, 2);
        var pointB = new Point(1, 2); // equal by value (record), different instance
        pointA.Should().NotBeNull();
        pointA.Should().Be(pointB).And.NotBe(new Point(9, 9));
        IShape shape = new Circle();
        shape.Should().BeOfType<Circle>();
        shape.Should().BeAssignableTo<IShape>();
        pointA.Should().BeSameAs(pointA);
        Console.WriteLine("Objects: NotNull/Be/NotBe/BeOfType/BeAssignableTo/BeSameAs all passed.");
 
        // 3. Booleans.
        true.Should().BeTrue();
        false.Should().BeFalse("the payload was valid");
        Console.WriteLine("Booleans: BeTrue/BeFalse passed.");
 
        // 4. Strings.
        "order-123".Should().Be("order-123").And.HaveLength(9);
        "Order saved".Should().Contain("saved").And.StartWith("Order").And.EndWith("saved");
        "Ada".Should().NotBeNullOrWhiteSpace();
        "order-42".Should().Match("order-*");
        Console.WriteLine("Strings: Be/HaveLength/Contain/StartWith/EndWith/NotBeNullOrWhiteSpace/Match passed.");
 
        // 5. Numbers.
        36.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(120);
        50m.Should().BeInRange(1m, 100m);
        3.Should().BePositive();
        (-3).Should().BeNegative();
        (0.1 + 0.2).Should().BeApproximately(0.3, 1e-9); // never compare floats with Be
        Console.WriteLine("Numbers: ordering/range/sign/BeApproximately passed.");
 
        // 6. Dates, durations, and other comparables - including a custom IComparable<T> struct.
        new DateTime(2026, 7, 15).Should().BeGreaterThan(new DateTime(2026, 1, 1));
        TimeSpan.FromMinutes(30).Should().BeInRange(TimeSpan.Zero, TimeSpan.FromHours(1));
        'B'.Should().BeGreaterThanOrEqualTo('B');
        new Money(10m).Should().BeGreaterThan(new Money(5m)).And.BeInRange(new Money(0m), new Money(20m));
        Console.WriteLine("Comparables: DateTime/TimeSpan/char/custom Money struct passed.");
 
        // 6b. Tolerance and predicate assertions: BeCloseTo for timestamps/durations that are only
        //     approximately equal, Match for conditions no built-in assertion covers.
        var savedAt = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);
        savedAt.AddMilliseconds(250).Should().BeCloseTo(savedAt, TimeSpan.FromSeconds(1));
        new DateTimeOffset(2026, 7, 15, 14, 0, 0, TimeSpan.FromHours(2))
            .Should().BeCloseTo(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero), TimeSpan.Zero);   // same instant, other offset
        TimeSpan.FromSeconds(10.2).Should().BeCloseTo(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250));
        42.Should().Match(n => n % 2 == 0).And.BeGreaterThan(40);
        ((object)"hello").Should().Match<string>(t => t.Length == 5);
        Console.WriteLine("Comparables (tolerance/predicate): BeCloseTo (DateTime/DateTimeOffset/TimeSpan) and Match passed.");
 
        // 7. Collections.
        var orders = new[] { "Ada", "Alan", "Grace" };
        orders.Should().NotBeEmpty().And.HaveCount(3);
        orders.Should().Contain("Ada").And.Contain(n => n.StartsWith("Al"));
        new[] { 2, 4, 6 }.Should().OnlyContain(a => a % 2 == 0);
        new[] { 42 }.Should().ContainSingle();
        new[] { 1, 2, 3 }.Should().BeEquivalentTo(new[] { 3, 2, 1 });
        Console.WriteLine("Collections: NotBeEmpty/HaveCount/Contain/OnlyContain/ContainSingle/BeEquivalentTo passed.");
 
        // 7b. Ordering, subset/superset and sequence assertions.
        new[] { 1, 2, 2, 3 }.Should().BeInAscendingOrder();                       // ties are allowed
        new[] { 3, 2, 1 }.Should().BeInDescendingOrder();
        new[] { ("Ada", 36), ("Alan", 41) }.Should().BeInAscendingOrder(p => p.Item2);   // by key
        new[] { "B", "a" }.Should().BeInAscendingOrder();                         // strings: ordinal, never culture-dependent
        new[] { "a", "B" }.Should().BeInAscendingOrder(StringComparer.CurrentCulture);   // opt in to culture-aware order
        new[] { 1, 2 }.Should().BeSubsetOf(new[] { 1, 2, 3 });
        new[] { 1, 2, 3 }.Should().BeSupersetOf(new[] { 3, 1 });
        var steps = new[] { "restore", "build", "test", "pack" };
        steps.Should().ContainInOrder("build", "pack");                           // relative order, gaps allowed
        steps.Should().ContainInConsecutiveOrder("build", "test");                // one unbroken run
        steps.Should().Match(list => list.Count == 4);
        Console.WriteLine("Collections (ordering/sets/sequences): BeInAscending/DescendingOrder/BeSubsetOf/BeSupersetOf/ContainInOrder/ContainInConsecutiveOrder/Match passed.");
 
        // The failure messages name what went wrong - show a few.
        ShowFailure(() => new[] { 1, 3, 2 }.Should().BeInAscendingOrder("the report is sorted"));
        ShowFailure(() => new[] { 1, 4 }.Should().BeSubsetOf(new[] { 1, 2 }));
        ShowFailure(() => steps.Should().ContainInConsecutiveOrder("build", "pack"));
        ShowFailure(() => savedAt.AddSeconds(5).Should().BeCloseTo(savedAt, TimeSpan.FromSeconds(1)));
 
        // 8. Dictionaries - plus the IDictionary-vs-IReadOnlyDictionary resolution gotcha.
        var scores = new Dictionary<string, int> { ["alice"] = 42, ["bob"] = 7 };
        scores.Should().ContainKey("alice").And.ContainValue(42);
        scores.Should().NotContainKey("legacy-flag");
 
        IDictionary<string, int> asDictionary = scores;
        IReadOnlyDictionary<string, int> asReadOnlyDictionary = scores;
        var dictionaryAssertion = asDictionary.Should();
        var collectionAssertion = asReadOnlyDictionary.Should(); // falls through: IReadOnlyDictionary doesn't implement IDictionary
        Console.WriteLine($"Dictionary resolution gotcha: IDictionary<,> -> {dictionaryAssertion.GetType().Name}, " +
            $"IReadOnlyDictionary<,> (same instance) -> {collectionAssertion.GetType().Name}");
 
        // 9. Guid - deliberately restricted: no ordering (Guid ordering isn't meaningful) and no
        //    BeSameAs (a boxed Guid's reference never reflects value equality).
        var id = Guid.NewGuid();
        id.Should().NotBe(Guid.Empty);
        id.Should().Be(id).And.NotBeNull();
        Console.WriteLine("Guid: Be/NotBe/BeNull/NotBeNull passed (no ordering/BeSameAs by design).");
 
        // 10. Exceptions, sync and async.
        var account = new Account();
        Action withdraw = () => account.Withdraw(-1);
        withdraw.Should().Throw<ArgumentException>()
            .WithMessage("*amount*")
            .Which.ParamName.Should().Be("amount");
 
        Action reconcile = account.Reconcile;
        reconcile.Should().Throw<InvalidOperationException>()
            .WithInnerException<TimeoutException>();
 
        Action ping = account.Ping;
        ping.Should().NotThrow();
 
        Console.WriteLine("Exceptions (sync): Throw/WithMessage/Which/WithInnerException/NotThrow passed.");
 
        RunAsyncExceptionAssertions(account).GetAwaiter().GetResult();
 
        RunEquivalencyDemo();
    }
 
    // Structural comparison: BeEquivalentTo compares members recursively (order-insensitive for collections),
    // reports every difference with its path, and the string/enum/BeOneOf additions.
    private static void RunEquivalencyDemo()
    {
        Console.WriteLine();
        Console.WriteLine("--- Structural equivalency and small additions ---");
 
        var order = new Order
        {
            Id = 7, Customer = "Ada", Shipping = new Address { City = "Oslo", Zip = "0150" },
            Lines = { new OrderLine { Sku = "A", Quantity = 1 }, new OrderLine { Sku = "B", Quantity = 2 } },
        };
 
        // An anonymous type is enough as an expectation: only its members are compared.
        order.Should().BeEquivalentTo(new { Id = 7, Shipping = new { City = "Oslo" } });
        Console.WriteLine("Anonymous expectation (Id, Shipping.City) passed.");
 
        // Collection order is ignored by default; WithStrictOrdering() makes it matter.
        var reversed = new Order { Id = 7, Customer = "Ada", Shipping = order.Shipping, Lines = { order.Lines[1], order.Lines[0] } };
        reversed.Should().BeEquivalentTo(order);
        Console.WriteLine("Same lines in a different order passed (order ignored).");
 
        // Every difference is listed with its path; Excluding(...) skips members ("Lines[].Sku" = on every line).
        var changed = new Order
        {
            Id = 8, Customer = "Bob", Shipping = new Address { City = "Bergen", Zip = "0150" },
            Lines = { new OrderLine { Sku = "A", Quantity = 1 }, new OrderLine { Sku = "B", Quantity = 5 } },
        };
        ShowFailure(() => changed.Should().BeEquivalentTo(order, "the copy must match"));
        changed.Should().BeEquivalentTo(order, o => o.Excluding("Id").Excluding("Customer").Excluding("Shipping.City").Excluding("Lines[].Quantity"));
        Console.WriteLine("Excluding(...) passed.");
 
        // The same for collections of DTOs, with element-relative exclusions.
        var dtos = new List<Address> { new() { City = "Oslo", Zip = "1" }, new() { City = "Rome", Zip = "2" } };
        dtos.Should().BeEquivalentTo(new[] { new { City = "Rome" }, new { City = "Oslo" } }, _ => { });
        Console.WriteLine("Collection overload (structural, order ignored) passed.");
 
        // Strings, BeOneOf and enums.
        "Order-123".Should().BeEquivalentTo("ORDER-123").And.MatchRegex(@"^Order-\d+$").And.ContainAll("Order", "123")
            .And.StartWith("order", StringComparison.OrdinalIgnoreCase).And.BeOneOf("Order-123", "Order-124");
        42.Should().BeOneOf(1, 42);
        var perms = Permissions.Read | Permissions.Write;
        perms.Should().HaveFlag(Permissions.Read).And.NotHaveFlag(Permissions.Admin).And.BeOneOf(Permissions.Read, perms);
        Permissions.Admin.Should().BeDefined();
        ShowFailure(() => perms.Should().HaveFlag(Permissions.Admin));
        Console.WriteLine("String, BeOneOf and enum assertions passed.");
    }
 
    private static void ShowFailure(Action failing)
    {
        try
        {
            failing();
            throw new InvalidOperationException("The demo expected this assertion to fail.");
        }
        catch (AssertionException ex)
        {
            Console.WriteLine($"  (expected failure) {ex.Message}");
        }
    }
 
    private static async Task RunAsyncExceptionAssertions(Account account)
    {
        Func<Task> saveNull = () => account.SaveAsync(null);
        await saveNull.Should().ThrowAsync<ArgumentNullException>();
 
        Func<Task> saveValid = () => account.SaveAsync(new object());
        await saveValid.Should().NotThrowAsync();
 
        Console.WriteLine("Exceptions (async): ThrowAsync/NotThrowAsync passed.");
    }
}