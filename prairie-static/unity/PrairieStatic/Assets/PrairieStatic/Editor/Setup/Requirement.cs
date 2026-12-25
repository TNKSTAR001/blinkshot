using System;
using System.Collections;
using System.Linq;

namespace PrairieStatic.Editor
{
    /// <summary>One project setting and the value the game needs. The same entry sets the value and checks it, so the two cannot drift apart.</summary>
    sealed class Requirement
    {
        readonly string _name, _wanted; readonly Func<string> _found; readonly Action _apply;

        Requirement(string name, string wanted, Func<string> found, Action apply) { _name = name; _wanted = wanted; _found = found; _apply = apply; }

        public static Requirement Of<T>(string name, T wanted, Func<T> get, Action<T> set) => new Requirement(name, Text(wanted), () => Text(get()), () => set(wanted));

        public bool Met => _found() == _wanted;
        public string Problem => _name + " is " + _found() + " and has to be " + _wanted + ".";
        public void Apply() { if (!Met) _apply(); }

        static string Text(object value) => value is string s ? "\"" + s + "\"" : value is IEnumerable list ? string.Join(", ", list.Cast<object>()) : value == null ? "nothing" : value.ToString();
    }
}
