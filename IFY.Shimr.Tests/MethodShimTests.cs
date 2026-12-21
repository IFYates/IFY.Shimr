using IFY.Shimr.Extensions;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

#pragma warning disable CA1822 // Mark members as static
#pragma warning disable IDE1006 // Naming Styles
namespace IFY.Shimr.Tests;

[TestClass]
public class MethodShimTests
{
    public interface IVoidMethodTest
    {
        void VoidMethod();
    }
    public interface IVoidMethodArgsTest
    {
        void VoidMethodArgs(string arg1, int arg2);
    }
    public interface IStringMethodTest
    {
        string StringMethod();
    }
    public interface IStringMethodArgsTest
    {
        string StringMethodArgs(string arg1, int arg2);
    }
    public interface IDifferentMethodSig
    {
        void DifferentMethodSig(string arg1);
    }

#if NET
    public interface IAddedMethod
    {
        bool AddedMethod(string arg1)
        {
            return true;
        }
    }
#endif

    [ExcludeFromCodeCoverage]
    public abstract class TestParentClass
    {
        internal bool VoidMethodCalled;
        public void VoidMethod()
        {
            VoidMethodCalled = true;
        }

        public abstract string StringMethod();

        public virtual string StringMethodArgs(string arg1, int arg2)
        {
            return "bad_result";
        }
    }

    [ExcludeFromCodeCoverage]
    public class TestClass : TestParentClass
    {
        internal object[] VoidMethodArgsCalled = null!;
        public void VoidMethodArgs(string arg1, int arg2)
        {
            VoidMethodArgsCalled = [arg1, arg2];
        }

        public override string StringMethod()
        {
            return "result";
        }

        public override string StringMethodArgs(string arg1, int arg2)
        {
            return arg1 + "-" + arg2;
        }

        public override string ToString()
        {
            return "TestClass.ToString";
        }

        public void DifferentMethodSig(int arg1)
        {
            _ = arg1;
        }
    }

    [TestMethod]
    public void VoidMethod_callable()
    {
        var obj = new TestClass();
        Assert.IsFalse(obj.VoidMethodCalled);

        var shim = obj.Shim<IVoidMethodTest>();
        shim!.VoidMethod();

        Assert.IsTrue(obj.VoidMethodCalled);
    }

    [TestMethod]
    public void VoidMethod_with_args_callable()
    {
        var obj = new TestClass();
        Assert.IsNull(obj.VoidMethodArgsCalled);

        var shim = obj.Shim<IVoidMethodArgsTest>();
        shim.VoidMethodArgs("arg1", 2);

        CollectionAssert.AreEquivalent(new object[] { "arg1", 2 }, obj.VoidMethodArgsCalled);
    }

    [TestMethod]
    public void StringMethod_callable()
    {
        var obj = new TestClass();

        var shim = obj.Shim<IStringMethodTest>();
        var res = shim.StringMethod();

        Assert.AreEqual("result", res);
    }

    [TestMethod]
    public void StringMethod_with_args_callable()
    {
        var obj = new TestClass();

        var shim = obj.Shim<IStringMethodArgsTest>();
        var res = shim.StringMethodArgs("arg1", 2);

        Assert.AreEqual("arg1-2", res);
    }

#if !SHIMR_SG
    [TestMethod]
    public void Method_signatures_must_match()
    {
        var obj = new TestClass();

        Assert.ThrowsException<System.MissingMemberException>(() =>
        {
            ShimBuilder.Shim<IDifferentMethodSig>(obj);
        });
    }
#endif

    [TestMethod]
    public void Multiple_calls_to_same_shim_returns_same_type()
    {
        var obj1 = new TestClass();
        var shim1 = obj1.Shim<IStringMethodTest>();
        var obj2 = new TestClass();
        var shim2 = obj2.Shim<IStringMethodTest>();

        Assert.AreSame(shim1.GetType(), shim2.GetType());
    }

    [TestMethod]
    public void ToString_forwards_to_underlying_instance_without_interface_declaration()
    {
        var obj = new TestClass();
        var shim = obj.Shim<IStringMethodTest>()!;

        Assert.AreEqual(obj.ToString(), shim.ToString());
    }

#if NET
    [TestMethod]
    public void Method_defined_in_facade_is_used()
    {
        var obj = new TestClass();
        var shim = obj.Shim<IAddedMethod>();

        Assert.IsTrue(shim.AddedMethod("TEST"));
    }
#endif

    [TestMethod]
    public void Null_instance_returns_null_shim()
    {
        TestClass? target = null;
        var shim = target.Shim<IStringMethodTest>();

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

    [TestMethod]
    public void Enumerable_extension_shims_each_element()
    {
        var items = new[]
        {
            new ThreadSafeTargetA(),
            new ThreadSafeTargetA()
        };

        var shims = items.Shim<IThreadSafeShim>()!;
        var list = new List<IThreadSafeShim?>();
        foreach (var s in shims)
        {
            list.Add(s);
        }

        Assert.HasCount(2, list);
        Assert.AreEqual("A", list[0]!.Value);
        Assert.AreEqual("A", list[1]!.Value);
    }
}
