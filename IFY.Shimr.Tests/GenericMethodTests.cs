using IFY.Shimr.Extensions;
using System;
using System.Collections.Generic;

#pragma warning disable IDE1006 // Naming Styles
namespace IFY.Shimr.Tests;

// https://github.com/IFYates/Shimterface/issues/5
[TestClass]
public class GenericMethodTests
{
    public class TestClass
    {
        internal bool WasCalled;

        public void BasicTest<T>()
        {
            WasCalled = true;
        }

        public T ReturnTest<T>()
            where T : class, IComparable
        {
            WasCalled = true;
            return (T)(object)"result";
        }

        public T FullTest<T>(T val)
            where T : class, IComparable
        {
            WasCalled = true;
            return val;
        }

        public IEnumerable<T> DeepTest<T>(Func<IEnumerable<T>> val)
            where T : class
        {
            WasCalled = true;
            return val();
        }


        public IDictionary<T1, T2> ComplexTest<T1, T2>(T1 key)
            where T1 : notnull
            where T2 : IEnumerable<T1>
        {
            WasCalled = true;
            return new Dictionary<T1, T2>
            {
                [key] = default!
            };
        }
    }

    public interface IBasicTestShim
    {
        void BasicTest<T>();
    }
    [TestMethod]
    public void Facade_can_include_generic_methods()
    {
        // Arrange
        var inst = new TestClass();

        var shim = inst.Shim<IBasicTestShim>();

        // Act
        Assert.IsFalse(inst.WasCalled);
        shim.BasicTest<string>();

        // Assert
        Assert.IsTrue(inst.WasCalled);
    }

    public interface IReturnTestShim
    {
        U ReturnTest<U>()
            where U : class, IComparable;
    }
    [TestMethod]
    public void Facade_of_generic_method_can_return_generic()
    {
        // Arrange
        var inst = new TestClass();

        var shim = inst.Shim<IReturnTestShim>();

        // Act
        Assert.IsFalse(inst.WasCalled);
        var res = shim.ReturnTest<string>();

        // Assert
        Assert.IsTrue(inst.WasCalled);
        Assert.AreSame("result", res);
    }

    public interface IFullTestShim
    {
        T FullTest<T>(T val)
            where T : class, IComparable;
    }
    [TestMethod]
    public void Facade_of_generic_method_can_send_and_receive_generic_types()
    {
        // Arrange
        var inst = new TestClass();

        var shim = inst.Shim<IFullTestShim>();

        var val = "Abcd1234";

        // Act
        Assert.IsFalse(inst.WasCalled);
        var res = shim.FullTest(val);

        // Assert
        Assert.IsTrue(inst.WasCalled);
        Assert.AreSame(val, res);
    }

    public interface IDeepTestShim
    {
        IEnumerable<T> DeepTest<T>(Func<IEnumerable<T>> val)
            where T : class;
    }
    [TestMethod]
    public void Facade_of_generic_method_can_send_and_receive_deep_generic_types()
    {
        // Arrange
        var inst = new TestClass();

        var shim = inst.Shim<IDeepTestShim>();

        var val = new[] { "Abcd1234" };

        // Act
        Assert.IsFalse(inst.WasCalled);
        var res = shim.DeepTest(() => val);

        // Assert
        Assert.IsTrue(inst.WasCalled);
        Assert.AreSame(val, res);
    }

    public interface IComplexTestShim
    {
        IDictionary<T1, T2> ComplexTest<T1, T2>(T1 key)
            where T1 : notnull
            where T2 : class, IEnumerable<T1>;
    }
    [TestMethod]
    public void Support_facade_of_complex_generics()
    {
        // Arrange
        var inst = new TestClass();

        var shim = inst.Shim<IComplexTestShim>();

        var val = "Abcd1234";

        // Act
        Assert.IsFalse(inst.WasCalled);
        var res = shim.ComplexTest<string, string[]>(val);

        // Assert
        Assert.IsTrue(inst.WasCalled);
        Assert.IsTrue(res.ContainsKey(val));
    }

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

    public class GenericPairTarget<TKey, TValue>
    {
        public GenericPairTarget(TKey key, TValue value)
        {
            Key = key;
            Value = value;
        }

        public TKey Key { get; }
        public TValue Value { get; }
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

    public class ArityTarget1<T>
    {
        public T First { get; set; } = default!;
    }

    public class ArityTarget2<T, U>
    {
        public T First { get; set; } = default!;
        public U Second { get; set; } = default!;
    }

    public interface IArityShim<T>
    {
        T First { get; }
    }

    public interface IArityShim<T, U>
    {
        T First { get; }
        U Second { get; }
    }

    [TestMethod]
    public void Generic_interfaces_with_different_arities_do_not_collide()
    {
        var t1 = new ArityTarget1<string> { First = "one" };
        var t2 = new ArityTarget2<string, int> { First = "two", Second = 2 };

        var s1 = t1.Shim<IArityShim<string>>()!;
        var s2 = t2.Shim<IArityShim<string, int>>()!;

        Assert.AreEqual("one", s1.First);
        Assert.AreEqual("two", s2.First);
        Assert.AreEqual(2, s2.Second);
    }
}
