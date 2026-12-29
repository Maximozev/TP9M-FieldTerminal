using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace FieldTerminal.Core;

/// <summary>
/// Uses another mod by name instead of being built against one version of it. A function that got an extra optional
/// parameter, another overload, or an enum instead of a text still works, and a missing one is an ordinary error.
/// </summary>
public static class LooseCall
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // Looking something up by its name takes far longer than using it, and the map is asked in every frame.
    private static readonly Dictionary<(Type, string), (MethodInfo Method, ParameterInfo[] Parameters)[]> Methods = [];
    private static readonly Dictionary<(Type, string), MemberInfo?> Members = [];

    public static object? Invoke(object target, string name, params object?[] args)
    {
        var key = (target.GetType(), name);
        // Public functions first, then the ones with the fewest parameters we know nothing about.
        if (!Methods.TryGetValue(key, out var methods))
            Methods[key] = methods = Types(key.Item1).SelectMany(t => t.GetMethods(All)).Where(m => m.Name == name && !m.IsGenericMethodDefinition)
                .Select(m => (m, m.GetParameters())).OrderBy(m => m.m.IsPublic ? 0 : 1).ThenBy(m => m.Item2.Length).ToArray();
        foreach ((MethodInfo method, ParameterInfo[] parameters) in methods)
            if (Fit(parameters, args) is { } fitted) return method.Invoke(target, fitted);
        throw new MissingMethodException(target.GetType().Name, name);
    }

    public static bool Has(object target, string method) => Types(target.GetType()).Any(t => t.GetMethods(All).Any(m => m.Name == method));

    /// <summary>A field or property, also a private one.</summary>
    public static object? Get(object target, string name)
    {
        MemberInfo? member = Member(target.GetType(), name);
        if (member is FieldInfo field) return field.GetValue(target);
        if (member is PropertyInfo property) return property.GetValue(target);
        throw new MissingMemberException(target.GetType().Name, name);
    }

    /// <summary>Like Get, but null when there is no such thing in this version.</summary>
    public static object? Find(object target, string name) => Member(target.GetType(), name) == null ? null : Get(target, name);

    /// <summary>The first of these names there is: another version may call the same part something else.</summary>
    public static object? GetAny(object target, params string[] names) =>
        Get(target, names.FirstOrDefault(n => Member(target.GetType(), n) != null) ?? names[0]);

    private static MemberInfo? Member(Type from, string name)
    {
        if (Members.TryGetValue((from, name), out MemberInfo? known)) return known;
        foreach (Type type in Types(from))
        {
            known = type.GetField(name, All);
            if (known == null && type.GetProperty(name, All) is { CanRead: true } property) known = property;
            if (known != null) break;
        }
        return Members[(from, name)] = known;
    }

    /// <summary>Changes a field, also a private one, also of a boxed value.</summary>
    public static void Set(object target, string name, object value)
    {
        if (Member(target.GetType(), name) is FieldInfo field) { field.SetValue(target, value); return; }
        throw new MissingMemberException(target.GetType().Name, name);
    }

    /// <summary>
    /// Looks through the fields of an object, and the fields of those, for the first part that fits. Private names
    /// change easily between versions, but what a part can do changes less.
    /// </summary>
    /// <param name="follow">Which objects to look inside.</param>
    public static object? FindPart(object from, Func<object, bool> fits, Func<Type, bool> follow, int depth = 4)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance) { from };
        var level = new List<object> { from };
        for (int i = 0; i < depth && level.Count > 0; i++)
        {
            var next = new List<object>();
            foreach (object holder in level)
                foreach (FieldInfo field in Types(holder.GetType()).SelectMany(t => t.GetFields(All)))
                {
                    if (field.FieldType.IsValueType || !follow(field.FieldType) && field.FieldType != typeof(object)) continue;
                    if (field.GetValue(holder) is not { } part || !follow(part.GetType()) || !seen.Add(part)) continue;
                    if (fits(part)) return part;
                    next.Add(part);
                }
            level = next;
        }
        return null;
    }

    private static IEnumerable<Type> Types(Type? type)
    {
        for (; type != null && type != typeof(object); type = type.BaseType) yield return type;
    }

    private static object?[]? Fit(ParameterInfo[] parameters, object?[] args)
    {
        var fitted = new object?[parameters.Length];
        int used = 0;
        for (int i = 0; i < parameters.Length; i++)
        {
            Type type = parameters[i].ParameterType;
            if (used < args.Length && Convert(args[used], type, out object? value)) { fitted[i] = value; used++; }
            else if (parameters[i].HasDefaultValue) fitted[i] = parameters[i].DefaultValue;
            else return null;
        }
        return used == args.Length ? fitted : null;
    }

    private static bool Convert(object? arg, Type type, out object? value)
    {
        value = arg;
        if (arg == null) return !type.IsValueType;
        if (type.IsInstanceOfType(arg)) return true;
        return type.IsEnum && arg is string text && Enum.TryParse(type, text, true, out value);
    }
}
