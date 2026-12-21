<div align="center">

![Bea](bea-256.png)

</div>

# Shimr
Utility for creating a dynamic object facade/proxy to allow for using an object as an interface that it does not explicitly implement.

[![Build & Test](https://github.com/IFYates/IFY.Shimr/actions/workflows/dotnet.yml/badge.svg)](https://github.com/IFYates/IFY.Shimr/actions/workflows/dotnet.yml)
[![Codacy Coverage](https://app.codacy.com/project/badge/Coverage/8f5585dd2c4f402893420e0ff7edf5f6)](https://app.codacy.com/gh/IFYates/IFY.Shimr/dashboard?utm_source=gh&utm_medium=referral&utm_content=&utm_campaign=Badge_coverage)
[![Mutation testing badge](https://img.shields.io/endpoint?style=flat&url=https%3A%2F%2Fbadge-api.stryker-mutator.io%2Fgithub.com%2FIFYates%2FIFY.Shimr%2Fmaster)](https://dashboard.stryker-mutator.io/reports/github.com/IFYates/IFY.Shimr/master)
[![Codacy Grade](https://app.codacy.com/project/badge/Grade/8f5585dd2c4f402893420e0ff7edf5f6)](https://app.codacy.com/gh/IFYates/IFY.Shimr/dashboard?utm_source=gh&utm_medium=referral&utm_content=&utm_campaign=Badge_grade)

There are [two packages options](https://github.com/IFYates/IFY.Shimr/wiki/Runtime-or-SourceGen.md):
1. "Runtime" - The original implementation using runtime-compiled types. Very little design-time assistance.
1. "SourceGen" - Source Generator implementation, providing design-time protection that the shim is valid.

Both packages should have feature parity.

Package|Latest Version|
-|-|-
Runtime | [![NuGet Version](https://img.shields.io/nuget/v/IFY.Shimr)](https://www.nuget.org/packages/IFY.Shimr/) [![NuGet Downloads](https://img.shields.io/nuget/dt/IFY.Shimr)](https://www.nuget.org/packages/IFY.Shimr/)
SourceGen | [![NuGet Version](https://img.shields.io/nuget/v/IFY.Shimr.SourceGen)](https://www.nuget.org/packages/IFY.Shimr.SourceGen/) [![NuGet Downloads](https://img.shields.io/nuget/dt/IFY.Shimr.SourceGen)](https://www.nuget.org/packages/IFY.Shimr.SourceGen/)

Formerly known as Shimterface:
[![NuGet Version](https://img.shields.io/nuget/v/Shimterface.Standard)](https://www.nuget.org/packages/Shimterface.Standard/)
![NuGet Downloads](https://img.shields.io/nuget/dt/Shimterface.Standard)

## Description
I'm sure we've all been in the situation where we've had to make use of a class from an external library (including mscorlib) that either doesn't implement any interface or doesn't implement one that can be used for any kind of Inversion of Control usage.
One approach is to implement a series of proxy objects that handle all of the required functionality, including proxies around returned values, and this can even be scripted (Powershell, T4, etc.) to prevent the arduous task of proxying every class you need.

You might also be frustrated that classes can't have an identical interface applied to them post-design. e.g.,

```C#
public class TestClass {
    public void Test() {
        ...
    }
}
public interface ITest {
    void Test();
}

ITest forcedCast = (ITest)new TestClass();
```

Given that `TestClass` implements all of `ITest` members, logically this would be a lovely language feature. Instead, we get a runtime `InvalidCastException`.

_Shimr_ solves and takes the effort out of this problem by compiling dynamic proxies to convert classes to the requested interface.
The above example can be fixed using _Shimr_ by doing:

```C#
ITest forcedCast = new TestClass().Shim<ITest>();
```

If you ever needed the original back again, then you simply unshim it:

```C#
TestClass originalObject = ShimBuilder.Unshim<TestClass>(forcedCast);
```

The wiki contains lots more examples and detailed coverage of usage.

## When to use Shimr
* **Use Shimr** when you need an interface over a sealed, static, or third-party class (including BCL types like `DateTime`, `Directory`, `Thread`) for dependency injection and unit testing — without hand-writing boilerplate wrapper classes.
* **Don't use Shimr** when you own the concrete type and can simply implement the interface directly.

## Runtime vs SourceGen

| Feature | `IFY.Shimr` (Runtime) | `IFY.Shimr.SourceGen` |
| --- | --- | --- |
| Resolution timing | Runtime (IL emit) | Compile-time (Roslyn source generator) |
| Type used for binding | Actual runtime type of instance | Compile-time type of expression |
| AOT / trimming friendly | No (`Reflection.Emit`) | Yes |

## Quick recipes

```csharp
using IFY.Shimr;
using IFY.Shimr.Extensions;

// 1. Instance shim + unshim
ITest facade = new TestClass().Shim<ITest>();
TestClass original = (TestClass)((IShim)facade).Unshim();

// 2. Rename or disambiguate a member
public interface IFacade {
    [Shim("LibrarySpecificName")] string CommonName();
    [Shim(typeof(IBaseInterface), "Value")] string BaseValue { get; }
}

// 3. Auto-unshim parameter / auto-shim return
public interface IConverter {
    IOther Convert([TypeShim(typeof(ConcreteArg))] IArg arg);
}

// 4. Static members & constructors
[StaticShim(typeof(TestClass))]
public interface ITestFactory {
    ITest Instance { get; }
    [ConstructorShim] ITest Create(string arg);
}
ITestFactory factory = ShimBuilder.Create<ITestFactory>();

// 5. Redirect or override a member with a helper
public interface ITarget {
    [ShimProxy(typeof(TargetHelpers), ProxyBehaviour.Override)]
    string Format(string input);
}
```

## Breaking changes
See the [breaking change wiki](https://github.com/IFYates/IFY.Shimr/wiki/Breaking-changes).

## Design principal
The purpose of Shimr is to improve testability and inversion-of-control; therefore, all behavioural decisions are designed to be implemented as application design-time.
This is not a mocking library.

Outside of setting up your DI/IOC container and facades, if you're referencing Shimr directly, it's likely that you're thinking about a different problem domain to the one solved by this library.

## Known Issues
* (Runtime) If the compilation of the proxy type fails but the application handles it, the Type-Interface combination is now not usable

## Future Ideas
* (Runtime) Generate assembly of compiled shims for direct reference
* Combine multiple target types to single shim
* Behavioural configuration to attributes (e.g., [Shim(IgnoreMissingMembers = true)])
