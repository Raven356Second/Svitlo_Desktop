---
name: dotnet-code-conventions
description: Personal C#/.NET coding conventions for writing, editing, refactoring or reviewing any C# code, including unit tests. Covers explicit types instead of var, mandatory braces on if statements, one class or interface per file, descriptions on every unit test (xUnit, NUnit, MSTest), and reusing existing methods instead of duplicating code. Make sure to use this skill whenever the user asks for C#, .NET, ASP.NET, Entity Framework, a class, interface, service, repository, controller or unit test, or shares .cs files, even if they do not mention coding style.
---

# .NET code conventions

These rules come from the user's own preferences as a .NET developer. They keep code readable and consistent across a codebase, so apply them to all C# you write or modify, and point out violations when reviewing existing code. If the user explicitly asks for something different in a specific case, follow the user.

## 1. Explicit types instead of `var`

Reading code should not require hovering over a variable to learn its type, especially for values that come from method calls.

**Simple types.** Declare simple types explicitly: `int`, `long`, `double`, `decimal`, `bool`, `char`, `string`, `DateTime`, `Guid`, `TimeSpan` and similar.

**Method and function results.** When assigning what a method returns, write the return type. This includes `Task<T>` results after `await`, LINQ results and calls to your own methods.

**Where `var` is still fine.** Use `var` only when the type is already written on the same line, as in an object creation expression. Also use it where the language requires it, such as anonymous types.

```csharp
// Good
int count = items.Count;
string name = user.GetDisplayName();
List<Order> orders = await _orderRepository.GetByCustomerAsync(customerId);
var order = new Order();

// Bad
var count = items.Count;
var name = user.GetDisplayName();
var orders = await _orderRepository.GetByCustomerAsync(customerId);
```

## 2. Always use braces with `if`

Every `if`, `else if` and `else` gets a braced block, even when the body is a single statement. Missing braces are a classic source of bugs when someone adds a second line later. Apply the same braces to the one-line "guard clause" style.

```csharp
// Good
if (user == null)
{
    throw new ArgumentNullException(nameof(user));
}

// Bad
if (user == null)
    throw new ArgumentNullException(nameof(user));
if (user == null) return;
```

## 3. One new class or interface per new file

Whenever you create a new class, interface, record or enum, put it in its own new file named after the type (`OrderService.cs`, `IOrderService.cs`). Do not append a new type to an existing file, and do not put two new types in one file. When presenting code in a chat reply, show each type under its own file name heading so the user can create each file separately.

## 4. Reuse existing code

Before writing new logic, check whether the codebase already does it.

1. Search the code you have access to (project files, uploaded files, code the user pasted) for methods that do the same or nearly the same thing.
2. If an existing method fits, call it. Do not copy its body.
3. If an existing method almost fits, extend or generalize it with a parameter or an overload, or extract the shared part into a helper that both callers use. Do not create a near-duplicate.
4. If you cannot see the rest of the codebase, say so briefly and ask whether a helper for this already exists, or clearly mark where an existing helper should be used.
5. When you do reuse something, mention which existing method you used.

## 5. Every unit test has a description

Each test method needs a human-readable description of what it verifies and under which condition. The description should read like a sentence, such as "Returns total with discount applied when the customer is a member". Do not repeat the method name.

First identify the framework from the project files (`.csproj` package references such as `xunit`, `NUnit`, `MSTest.TestFramework`) or from the existing tests. If it is not clear, ask the user which framework they use. Do not mix frameworks in one project.

### xUnit

xUnit has no separate description attribute. The equivalent is `DisplayName` on the test attribute.

```csharp
[Fact(DisplayName = "Returns total with discount applied when customer is a member")]
public void CalculateTotal_MemberCustomer_AppliesDiscount()
{
    // ...
}

[Theory(DisplayName = "Rejects quantities that are zero or negative")]
[InlineData(0)]
[InlineData(-1)]
public void AddItem_InvalidQuantity_Throws(int quantity)
{
    // ...
}
```

### NUnit

Use the `Description` attribute, or the `Description` property on the test attribute. Use one style consistently within a project.

```csharp
[Test]
[Description("Returns total with discount applied when customer is a member")]
public void CalculateTotal_MemberCustomer_AppliesDiscount()
{
    // ...
}

[TestCase(0, Description = "Rejects zero quantity")]
[TestCase(-1, Description = "Rejects negative quantity")]
public void AddItem_InvalidQuantity_Throws(int quantity)
{
    // ...
}
```

### MSTest

Use the `[Description]` attribute. For data-driven tests, `DisplayName` on the data attribute can describe each case.

```csharp
[TestMethod]
[Description("Returns total with discount applied when customer is a member")]
public void CalculateTotal_MemberCustomer_AppliesDiscount()
{
    // ...
}

[DataTestMethod]
[DataRow(0, DisplayName = "Zero quantity")]
[DataRow(-1, DisplayName = "Negative quantity")]
[Description("Rejects quantities that are zero or negative")]
public void AddItem_InvalidQuantity_Throws(int quantity)
{
    // ...
}
```

## Final check before answering

Before sending C# code, scan it once for:
- any `var` that holds a simple type or a method result
- any `if` or `else` without braces
- more than one new type sharing a file, or a new type added to an existing file
- logic that duplicates something that already exists
- any test method without a description
