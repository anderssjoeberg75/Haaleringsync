using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace HaaleSync.Tests
{
    /// <summary>Marks a public static, parameterless method as a test.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class TestAttribute : Attribute { }

    public class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void Equal(object expected, object actual, string what = "")
        {
            if (!object.Equals(expected, actual))
                throw new AssertionException(Prefix(what) + "expected <" + Show(expected) + "> but was <" + Show(actual) + ">");
        }

        public static void Near(double expected, double? actual, double tolerance = 0.01, string what = "")
        {
            if (!actual.HasValue || Math.Abs(expected - actual.Value) > tolerance)
                throw new AssertionException(Prefix(what) + "expected ~" + expected + " but was <" + Show(actual) + ">");
        }

        public static void True(bool condition, string what = "")
        {
            if (!condition)
                throw new AssertionException(Prefix(what) + "expected true");
        }

        public static void False(bool condition, string what = "")
        {
            if (condition)
                throw new AssertionException(Prefix(what) + "expected false");
        }

        public static void Null(object value, string what = "")
        {
            if (value != null)
                throw new AssertionException(Prefix(what) + "expected null but was <" + Show(value) + ">");
        }

        public static void Contains(string expected, string actual, string what = "")
        {
            if (actual == null || actual.IndexOf(expected, StringComparison.Ordinal) < 0)
                throw new AssertionException(Prefix(what) + "expected text containing <" + expected + "> but was <" + Show(actual) + ">");
        }

        private static string Prefix(string what)
        {
            return string.IsNullOrEmpty(what) ? "" : what + ": ";
        }

        private static string Show(object o)
        {
            return o == null ? "null" : o.ToString();
        }
    }

    public static class TestRunner
    {
        public static int Main(string[] args)
        {
            var tests = typeof(TestRunner).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0)
                .Where(m => args.Length == 0 || args.Any(a => (m.DeclaringType.Name + "." + m.Name).Contains(a)))
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name)
                .ToList();

            var failures = new List<string>();
            foreach (var test in tests)
            {
                string name = test.DeclaringType.Name + "." + test.Name;
                try
                {
                    test.Invoke(null, null);
                    Console.WriteLine("PASS " + name);
                }
                catch (TargetInvocationException ex)
                {
                    Exception inner = ex.InnerException ?? ex;
                    failures.Add(name);
                    Console.WriteLine("FAIL " + name + ": " + inner.GetType().Name + ": " + inner.Message);
                }
            }

            Console.WriteLine();
            Console.WriteLine((tests.Count - failures.Count) + " passed, " + failures.Count + " failed");
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
