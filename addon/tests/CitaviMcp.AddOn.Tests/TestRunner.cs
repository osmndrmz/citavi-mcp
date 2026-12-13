using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CitaviMcp.AddOn.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class FactAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class TheoryAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    internal sealed class InlineDataAttribute : Attribute
    {
        public object[] Args { get; }
        public InlineDataAttribute(params object[] args) => Args = args ?? Array.Empty<object>();
    }

    internal sealed class TestAssertionException : Exception
    {
        public TestAssertionException(string message) : base(message) { }
    }

    internal static class Assert
    {
        public static void True(bool condition, string message = null)
        {
            if (!condition) throw new TestAssertionException(message ?? "Expected true, got false.");
        }

        public static void True(bool? condition, string message = null)
        {
            if (condition != true) throw new TestAssertionException(message ?? $"Expected true, got {condition?.ToString() ?? "null"}.");
        }

        public static void False(bool condition, string message = null)
        {
            if (condition) throw new TestAssertionException(message ?? "Expected false, got true.");
        }

        public static void False(bool? condition, string message = null)
        {
            if (condition != false) throw new TestAssertionException(message ?? $"Expected false, got {condition?.ToString() ?? "null"}.");
        }

        public static void NotNull(object value)
        {
            if (value == null) throw new TestAssertionException("Expected non-null value.");
        }

        public static void Equal(int expected, int? actual)
        {
            if (actual != expected) throw new TestAssertionException($"Expected {expected}, got {actual?.ToString() ?? "null"}.");
        }

        public static void Equal<T>(IEnumerable<T> expected, IEnumerable<T> actual)
        {
            NotNull(expected);
            NotNull(actual);
            var l1 = expected.ToList();
            var l2 = actual.ToList();
            if (!l1.SequenceEqual(l2))
                throw new TestAssertionException($"Expected sequence [{string.Join(", ", l1)}], got [{string.Join(", ", l2)}].");
        }

        public static void Equal<T>(T expected, T actual)
        {
            if (!(expected is string) && expected is IEnumerable e1 && actual is IEnumerable e2)
            {
                var l1 = e1.Cast<object>().ToList();
                var l2 = e2.Cast<object>().ToList();
                if (!l1.SequenceEqual(l2))
                {
                    throw new TestAssertionException(
                        $"Expected sequence [{string.Join(", ", l1)}], got [{string.Join(", ", l2)}].");
                }
                return;
            }

            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new TestAssertionException($"Expected '{expected}', got '{actual}'.");
        }

        public static void Empty(IEnumerable items)
        {
            NotNull(items);
            foreach (var _ in items)
                throw new TestAssertionException("Expected empty collection.");
        }

        public static void NotEmpty(IEnumerable items)
        {
            NotNull(items);
            foreach (var _ in items) return;
            throw new TestAssertionException("Expected non-empty collection.");
        }

        public static T Single<T>(IEnumerable<T> items)
        {
            NotNull(items);
            var list = items.ToList();
            if (list.Count != 1)
                throw new TestAssertionException($"Expected single item, found {list.Count}.");
            return list[0];
        }

        public static void Contains(string expectedSubstring, string actualString)
        {
            if (actualString == null || actualString.IndexOf(expectedSubstring, StringComparison.Ordinal) < 0)
                throw new TestAssertionException($"Expected '{actualString}' to contain '{expectedSubstring}'.");
        }

        public static void Contains<T>(T expected, IEnumerable<T> collection)
        {
            NotNull(collection);
            if (!collection.Contains(expected))
                throw new TestAssertionException($"Expected collection to contain '{expected}'.");
        }

        public static void Contains<T>(IEnumerable<T> collection, Predicate<T> filter)
        {
            NotNull(collection);
            foreach (var item in collection)
            {
                if (filter(item)) return;
            }
            throw new TestAssertionException("No element matched expected predicate.");
        }
    }

    internal static class TestRunner
    {
        private static int Main()
        {
            var total = 0;
            var passed = 0;
            var failed = 0;

            var types = typeof(TestRunner).Assembly.GetTypes()
                .Where(t => t.IsClass && t.IsPublic && !t.IsAbstract)
                .OrderBy(t => t.Name, StringComparer.Ordinal);

            foreach (var type in types)
            {
                foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public).OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    if (method.GetCustomAttribute<FactAttribute>() != null)
                    {
                        RunOne(type, method, Array.Empty<object>(), ref total, ref passed, ref failed);
                    }
                    else if (method.GetCustomAttribute<TheoryAttribute>() != null)
                    {
                        foreach (var data in method.GetCustomAttributes<InlineDataAttribute>())
                        {
                            RunOne(type, method, data.Args, ref total, ref passed, ref failed);
                        }
                    }
                }
            }

            Console.WriteLine($"Total: {total}, Passed: {passed}, Failed: {failed}");
            return failed == 0 ? 0 : 1;
        }

        private static void RunOne(Type type, MethodInfo method, object[] args, ref int total, ref int passed, ref int failed)
        {
            total++;
            var argDesc = args.Length == 0 ? "" : $"({string.Join(", ", args.Select(a => a?.ToString() ?? "null"))})";
            var label = $"{type.Name}.{method.Name}{argDesc}";
            object instance = null;
            try
            {
                instance = Activator.CreateInstance(type);
                method.Invoke(instance, args);
                passed++;
                Console.WriteLine($"PASS  {label}");
            }
            catch (Exception ex)
            {
                failed++;
                var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                Console.Error.WriteLine($"FAIL  {label}: {inner.Message}");
            }
            finally
            {
                (instance as IDisposable)?.Dispose();
            }
        }
    }
}
