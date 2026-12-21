using IFY.Shimr.Extensions;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

#pragma warning disable CA1822 // Mark members as static
namespace IFY.Shimr.SourceGen.Tests;

[TestClass]
public class SourceGenBugFixTests
{
    public class ConstraintTarget
    {
        public T CreateAndCompare<T>()
            where T : class, IComparable, new()
        {
            return new T();
        }

        public int SizeOfUnmanaged<T>(T value)
            where T : unmanaged
        {
            return value.GetHashCode();
        }
    }

    public interface IConstraintShim
    {
        T CreateAndCompare<T>()
            where T : class, IComparable, new();

        int SizeOfUnmanaged<T>(T value)
            where T : unmanaged;
    }

    public class ComparableNew : IComparable
    {
        public int Value { get; set; }
        public int CompareTo(object? obj) => 0;
    }

    [TestMethod]
    public void Generic_method_with_new_and_class_constraints_compiles_and_runs()
    {
        var target = new ConstraintTarget();
        var shim = target.Shim<IConstraintShim>()!;

        var created = shim.CreateAndCompare<ComparableNew>();
        Assert.IsNotNull(created);
        Assert.AreEqual(42.GetHashCode(), shim.SizeOfUnmanaged(42));
    }

    public class MultiIndexerTarget
    {
        private readonly Dictionary<(int, string), string> _data = [];

        public string this[int row, string col]
        {
            get => _data[(row, col)];
            set => _data[(row, col)] = value;
        }
    }

    public interface IMultiIndexerShim
    {
        string this[int row, string col] { get; set; }
    }

    [TestMethod]
    public void Multi_parameter_indexer_works()
    {
        var target = new MultiIndexerTarget();
        var shim = target.Shim<IMultiIndexerShim>()!;

        shim[2, "name"] = "Shimr";

        Assert.AreEqual("Shimr", shim[2, "name"]);
        Assert.AreEqual("Shimr", target[2, "name"]);
    }

    public static class StaticEventTarget
    {
        public static event EventHandler? Raised;
        public static void Raise() => Raised?.Invoke(null, EventArgs.Empty);
    }

    [StaticShim(typeof(StaticEventTarget))]
    public interface IStaticEventShim
    {
        event EventHandler? Raised;
        void Raise();
    }

    [TestMethod]
    public void Static_event_can_be_subscribed_via_factory_shim()
    {
        var factory = ShimBuilder.Create<IStaticEventShim>();
        var fired = false;
        void handler(object? _1, EventArgs _2) => fired = true;

        factory.Raised += handler;
        try
        {
            factory.Raise();
        }
        finally
        {
            factory.Raised -= handler;
        }

        Assert.IsTrue(fired);
    }

    public class GrandParent { }
    public class Parent : GrandParent { }
    public class Child : Parent { }

    public class HierarchyTarget
    {
        public Child GetItem() => new();
    }

    public interface IHierarchyShim
    {
        GrandParent GetItem();
    }

    [TestMethod]
    public void Multi_level_base_class_return_type_matches_without_shimming()
    {
        var target = new HierarchyTarget();
        var shim = target.Shim<IHierarchyShim>()!;

        var item = shim.GetItem();

        Assert.IsInstanceOfType<Child>(item);
    }

    public class GenericPairTarget<TKey, TValue>(TKey key, TValue value)
    {
        public TKey Key { get; } = key;
        public TValue Value { get; } = value;
    }

    public interface IGenericPairShim<TKey, TValue>
    {
        TKey Key { get; }
        TValue Value { get; }
    }

    [TestMethod]
    public void Multi_type_parameter_generic_shim_works()
    {
        var target = new GenericPairTarget<string, int>("answer", 42);
        var shim = target.Shim<IGenericPairShim<string, int>>()!;

        Assert.AreEqual("answer", shim.Key);
        Assert.AreEqual(42, shim.Value);
    }

    [TestMethod]
    public void Null_instance_returns_null_shim()
    {
        ConstraintTarget? target = null;
        var shim = target.Shim<IConstraintShim>();

        Assert.IsNull(shim);
    }

    public class ThreadSafeTargetA { public string Value => "A"; }
    public class ThreadSafeTargetB : ThreadSafeTargetA { }
    public class ThreadSafeTargetC : ThreadSafeTargetA { }

    public interface IThreadSafeShim
    {
        string Value { get; }
    }

    [TestMethod]
    public void Concurrent_shim_resolution_is_thread_safe()
    {
        _ = new ThreadSafeTargetA().Shim<IThreadSafeShim>();
        object[] targets = [new ThreadSafeTargetB(), new ThreadSafeTargetC()];

        Parallel.For(0, 200, i =>
        {
            var shim = targets[i % targets.Length].Shim<IThreadSafeShim>()!;
            Assert.AreEqual("A", shim.Value);
        });
    }

    public class ProxyOverloadTarget
    {
        public string Format(string input) => input;
        public string Format(int input) => input.ToString();
    }

    public static class ProxyOverloadHelpers
    {
        public static string Format(IProxyOverloadShim self, string differentName)
            => "S:" + self.Format(differentName);

        public static string Format(IProxyOverloadShim self, int otherName)
            => "I:" + self.Format(otherName);
    }

    public interface IProxyOverloadShim
    {
        [ShimProxy(typeof(ProxyOverloadHelpers), ProxyBehaviour.Override)]
        string Format(string input);

        [ShimProxy(typeof(ProxyOverloadHelpers), ProxyBehaviour.Override)]
        string Format(int input);
    }

    [TestMethod]
    public void Overloaded_recursive_proxy_methods_with_different_param_names_work()
    {
        var target = new ProxyOverloadTarget();
        var shim = target.Shim<IProxyOverloadShim>()!;

        Assert.AreEqual("S:hi", shim.Format("hi"));
        Assert.AreEqual("I:7", shim.Format(7));
    }
}
