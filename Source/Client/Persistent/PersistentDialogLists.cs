#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;

namespace Multiplayer.Client.Persistent
{
    /// <summary>
    /// Game-free helpers for saving a <see cref="List{T}"/> captured by a persistent dialog's delegate.
    /// The list itself is saved as the field-value indices of its elements; every element is its own field value,
    /// so each one keeps the save mode its type needs (value, def, reference, deep).
    /// Not covered: elements that need their own object graph (delegates, compiler-generated closures - their
    /// targets/fields are not walked), arrays, HashSet, Dictionary and other collections.
    /// </summary>
    public static class PersistentDialogLists
    {
        public const int NullIndex = -1;

        /// <summary>The element type of a closed <c>List&lt;T&gt;</c>, else null.</summary>
        public static Type ElementType(Type type)
        {
            if (type == null || !type.IsGenericType || type.ContainsGenericParameters) return null;
            return type.GetGenericTypeDefinition() == typeof(List<>) ? type.GetGenericArguments()[0] : null;
        }

        public static bool IsList(Type type) => ElementType(type) != null;

        /// <summary>The elements of a list value (empty for null).</summary>
        public static IEnumerable<object> Elements(object list)
        {
            if (list is not IList items) yield break;
            foreach (var item in items)
                yield return item;
        }

        /// <summary>
        /// The values a captured field contributes to the dialog's field values, in save order: the field value
        /// itself (a list by its runtime type, so interface-typed fields count), then each non-null list element,
        /// recursively for nested lists. Shared lists/elements repeat here; the caller dedupes by Equals.
        /// </summary>
        public static IEnumerable<(Type type, object value)> Walk(Type declaredType, object value)
        {
            var type = value != null && IsList(value.GetType()) ? value.GetType() : declaredType;
            yield return (type, value);

            if (!IsList(type)) yield break;

            foreach (var element in Elements(value))
                if (element != null && !ReferenceEquals(element, value))
                    foreach (var inner in Walk(ElementSaveType(type, element), element))
                        yield return inner;
        }

        /// <summary>
        /// Splits a (nested) list type into its innermost non-list element type and the nesting depth, so it can be
        /// saved by element type name: a List&lt;X&gt; full name embeds assembly versions.
        /// </summary>
        public static Type Decompose(Type listType, out int depth)
        {
            depth = 0;
            var type = listType;
            while (IsList(type))
            {
                type = ElementType(type);
                depth++;
            }
            return depth == 0 ? null : type;
        }

        /// <summary>Inverse of <see cref="Decompose"/>; null for a null element type or depth &lt; 1.</summary>
        public static Type Compose(Type elementType, int depth)
        {
            if (elementType == null || depth < 1) return null;
            var type = elementType;
            for (var i = 0; i < depth; i++)
                type = typeof(List<>).MakeGenericType(type);
            return type;
        }

        /// <summary>The field type an element is saved as: its runtime type, or the declared element type for null.</summary>
        public static Type ElementSaveType(Type listType, object element) => element?.GetType() ?? ElementType(listType);

        /// <summary>
        /// Index of every element in the field values; null elements are <see cref="NullIndex"/>.
        /// A null list gives null (saved as null, loaded as a null list rather than an empty one).
        /// </summary>
        public static List<int> Indices(object list, Func<object, int> indexOf)
        {
            if (list == null) return null;
            var result = new List<int>();
            foreach (var item in Elements(list))
                result.Add(item == null ? NullIndex : indexOf(item));
            return result;
        }

        /// <summary>A new, empty list of the given closed <c>List&lt;T&gt;</c> type.</summary>
        public static IList Create(Type listType)
        {
            if (!IsList(listType))
                throw new ArgumentException($"Not a closed List<T>: {listType}");
            return (IList)Activator.CreateInstance(listType);
        }

        /// <summary>
        /// Refills <paramref name="list"/> from saved indices. An index that resolves to nothing becomes the element
        /// type's default (null for reference types); a value of the wrong type is skipped and reported.
        /// </summary>
        /// <returns>The number of elements that could not be restored as saved.</returns>
        public static int Fill(IList list, Type listType, IEnumerable<int> indices, Func<int, object> resolve,
            Action<string> warn = null)
        {
            var elementType = ElementType(listType) ?? throw new ArgumentException($"Not a closed List<T>: {listType}");
            var lost = 0;
            list.Clear();

            foreach (var index in indices ?? Array.Empty<int>())
            {
                var item = index == NullIndex ? null : resolve(index);

                if (item == null)
                {
                    if (index != NullIndex)
                    {
                        lost++;
                        warn?.Invoke($"element at field value {index} did not load");
                    }

                    list.Add(elementType.IsValueType ? Activator.CreateInstance(elementType) : null);
                    continue;
                }

                if (!elementType.IsInstanceOfType(item))
                {
                    lost++;
                    warn?.Invoke($"element {item.GetType()} is not a {elementType}, dropped");
                    continue;
                }

                list.Add(item);
            }

            return lost;
        }

        /// <summary>
        /// Whether a thing referenced by a dialog exists only in that dialog (so it has to be deep-saved there):
        /// not spawned, not inside any thing holder and not kept by the world pawns. Anything else is saved by
        /// its owner and a deep save here would load it twice.
        /// </summary>
        public static bool ExistsOnlyInDialog(bool spawned, bool held, bool worldPawn) => !spawned && !held && !worldPawn;
    }
}
