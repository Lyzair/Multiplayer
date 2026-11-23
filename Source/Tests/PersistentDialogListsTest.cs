using System.Collections;
using Multiplayer.Client.Persistent;

namespace Tests;

public class PersistentDialogListsTest
{
    private sealed class Item;

    [Test]
    public void RecognisesClosedListsOnly()
    {
        Assert.That(PersistentDialogLists.ElementType(typeof(List<Item>)), Is.EqualTo(typeof(Item)));
        Assert.That(PersistentDialogLists.ElementType(typeof(List<int>)), Is.EqualTo(typeof(int)));
        Assert.That(PersistentDialogLists.IsList(typeof(List<>)), Is.False);
        Assert.That(PersistentDialogLists.IsList(typeof(IEnumerable<Item>)), Is.False);
        Assert.That(PersistentDialogLists.IsList(typeof(Item[])), Is.False);
        Assert.That(PersistentDialogLists.IsList(typeof(Dictionary<int, Item>)), Is.False);
        Assert.That(PersistentDialogLists.IsList(null!), Is.False);
    }

    [Test]
    public void ElementSaveTypeIsRuntimeTypeOrDeclared()
    {
        Assert.That(PersistentDialogLists.ElementSaveType(typeof(List<object>), "x"), Is.EqualTo(typeof(string)));
        Assert.That(PersistentDialogLists.ElementSaveType(typeof(List<object>), null), Is.EqualTo(typeof(object)));
    }

    [Test]
    public void RoundTripsThroughFieldValueIndices()
    {
        // Stand-in for the dialog's field values: each element is one entry, shared elements collapse.
        var a = new Item();
        var b = new Item();
        var fieldValues = new List<object> { "closure", a, b };
        var original = new List<Item> { a, b, null!, a };

        var indices = PersistentDialogLists.Indices(original, e => fieldValues.IndexOf(e));
        Assert.That(indices, Is.EqualTo(new[] { 1, 2, PersistentDialogLists.NullIndex, 1 }));

        var loaded = PersistentDialogLists.Create(typeof(List<Item>));
        var lost = PersistentDialogLists.Fill(loaded, typeof(List<Item>), indices, i => fieldValues.ElementAtOrDefault(i));

        Assert.That(lost, Is.Zero);
        Assert.That(loaded, Is.InstanceOf<List<Item>>());
        Assert.That(loaded.Cast<object>().ToList(), Is.EqualTo(new object[] { a, b, null!, a }));
        Assert.That(loaded[0], Is.SameAs(loaded[3]));
    }

    [Test]
    public void FillKeepsTheInstanceSoEarlierHoldersSeeTheElements()
    {
        // The list is created in LoadingVars (a display class takes the instance) and filled in PostLoadInit.
        var list = PersistentDialogLists.Create(typeof(List<string>));
        var holder = list;
        PersistentDialogLists.Fill(list, typeof(List<string>), new[] { 0 }, _ => "x");
        Assert.That(holder, Is.EqualTo(new[] { "x" }));
    }

    [Test]
    public void FillReplacesPreviousContent()
    {
        var list = new List<int> { 7, 8 };
        PersistentDialogLists.Fill(list, typeof(List<int>), new[] { 0 }, _ => 3);
        Assert.That(list, Is.EqualTo(new[] { 3 }));
    }

    [Test]
    public void ValueElementsRoundTrip()
    {
        var fieldValues = new List<object> { 3, 5 };
        var indices = PersistentDialogLists.Indices(new List<int> { 5, 3, 5 }, e => fieldValues.IndexOf(e));
        var list = PersistentDialogLists.Create(typeof(List<int>));
        PersistentDialogLists.Fill(list, typeof(List<int>), indices, i => fieldValues[i]);
        Assert.That(list, Is.EqualTo(new[] { 5, 3, 5 }));
    }

    [Test]
    public void LostElementsBecomeDefaultAndAreReported()
    {
        var warnings = new List<string>();
        var refs = PersistentDialogLists.Create(typeof(List<Item>));
        var lost = PersistentDialogLists.Fill(refs, typeof(List<Item>), new[] { 4 }, _ => null, warnings.Add);
        Assert.That(lost, Is.EqualTo(1));
        Assert.That(refs.Count, Is.EqualTo(1));
        Assert.That(refs[0], Is.Null);

        var values = PersistentDialogLists.Create(typeof(List<int>));
        PersistentDialogLists.Fill(values, typeof(List<int>), new[] { 4 }, _ => null, warnings.Add);
        Assert.That(values[0], Is.EqualTo(0));
        Assert.That(warnings, Has.Count.EqualTo(2));
    }

    [Test]
    public void WrongTypedElementsAreDropped()
    {
        var warnings = new List<string>();
        var list = PersistentDialogLists.Create(typeof(List<Item>));
        var lost = PersistentDialogLists.Fill(list, typeof(List<Item>), new[] { 0, 1 },
            i => i == 0 ? "not an item" : new Item(), warnings.Add);
        Assert.That(lost, Is.EqualTo(1));
        Assert.That(list.Count, Is.EqualTo(1));
        Assert.That(list[0], Is.InstanceOf<Item>());
        Assert.That(warnings, Has.Count.EqualTo(1));
    }

    [Test]
    public void NullIndicesFillAnEmptyList()
    {
        var list = PersistentDialogLists.Create(typeof(List<Item>));
        Assert.That(PersistentDialogLists.Fill(list, typeof(List<Item>), null!, _ => null), Is.Zero);
        Assert.That(list, Is.Empty);
    }

    [Test]
    public void CreateRejectsNonLists()
    {
        Assert.Throws<ArgumentException>(() => PersistentDialogLists.Create(typeof(IList)));
        Assert.Throws<ArgumentException>(() =>
            PersistentDialogLists.Fill(new ArrayList(), typeof(ArrayList), new[] { 0 }, _ => 1));
    }

    // Mirrors PersistentDialog.DelegateValues: walk every captured field, dedupe by Equals (FieldSaveEquality).
    private static List<(Type type, object? value)> FieldValues(params (Type declared, object? value)[] fields)
    {
        var result = new List<(Type type, object? value)>();
        foreach (var (declared, value) in fields)
            foreach (var v in PersistentDialogLists.Walk(declared, value!))
                if (!result.Any(r => Equals(r.value, v.value)))
                    result.Add(v);
        return result;
    }

    [Test]
    public void WalkPutsTheListBeforeItsElements()
    {
        var a = new Item();
        var b = new Item();
        var list = new List<Item> { a, null!, b };

        var walked = PersistentDialogLists.Walk(typeof(IEnumerable<Item>), list).ToList();

        Assert.That(walked.Select(w => w.value), Is.EqualTo(new object[] { list, a, b }));
        // An interface-typed field holding a List<T> is saved by the list's runtime type.
        Assert.That(walked[0].type, Is.EqualTo(typeof(List<Item>)));
        Assert.That(walked[1].type, Is.EqualTo(typeof(Item)));
    }

    [Test]
    public void WalkSavesNonListsAndNullsAsTheyAre()
    {
        Assert.That(PersistentDialogLists.Walk(typeof(List<Item>), null!).ToList(),
            Is.EqualTo(new[] { (typeof(List<Item>), (object)null!) }));
        var item = new Item();
        Assert.That(PersistentDialogLists.Walk(typeof(object), item).Single(), Is.EqualTo((typeof(object), (object)item)));
    }

    [Test]
    public void SharedListsAndElementsAreOneFieldValue()
    {
        var a = new Item();
        var list = new List<Item> { a, a };
        var values = FieldValues((typeof(List<Item>), list), (typeof(Item), a), (typeof(List<Item>), list));

        Assert.That(values.Select(v => v.value), Is.EqualTo(new object[] { list, a }));
        var indices = PersistentDialogLists.Indices(list, e => values.FindIndex(v => Equals(v.value, e)));
        Assert.That(indices, Is.EqualTo(new[] { 1, 1 }));
    }

    [Test]
    public void NestedListsRoundTrip()
    {
        var a = new Item();
        var b = new Item();
        var inner1 = new List<Item> { a };
        var inner2 = new List<Item> { b, a };
        var outer = new List<List<Item>> { inner1, inner2, inner1 };

        var values = FieldValues((typeof(List<List<Item>>), outer));
        Assert.That(values.Select(v => v.value), Is.EqualTo(new object[] { outer, inner1, a, inner2, b }));

        int IndexOf(object e) => values.FindIndex(v => Equals(v.value, e));

        // Load: every list is created first (LoadingVars), then filled (PostLoadInit) in field-value order.
        var loaded = values.Select(v => PersistentDialogLists.IsList(v.type)
            ? (object)PersistentDialogLists.Create(v.type) : v.value).ToList();
        for (var i = 0; i < values.Count; i++)
            if (PersistentDialogLists.IsList(values[i].type))
                PersistentDialogLists.Fill((IList)loaded[i]!, values[i].type,
                    PersistentDialogLists.Indices(values[i].value, IndexOf), j => loaded[j]);

        var result = (List<List<Item>>)loaded[0]!;
        Assert.That(result, Has.Count.EqualTo(3));
        Assert.That(result[0], Is.SameAs(result[2]));
        Assert.That(result[1], Is.EqualTo(new[] { b, a }));
        Assert.That(result[0].Single(), Is.SameAs(result[1][1]));
    }

    [Test]
    public void NullListSavesNoItems()
    {
        // Saved as null and loaded as null (LoadingVars creates a list only when items were saved), never as an
        // empty list that a null-typed sibling field could alias.
        Assert.That(PersistentDialogLists.Indices(null!, _ => 0), Is.Null);
        Assert.That(PersistentDialogLists.Indices(new List<Item>(), _ => 0), Is.Empty);

        var values = FieldValues((typeof(List<Item>), null), (typeof(Item), null));
        Assert.That(values, Has.Count.EqualTo(1), "nulls dedupe to one entry, which therefore has to load as null");
    }

    [Test]
    public void ListTypesSaveByElementTypeAndDepth()
    {
        Assert.That(PersistentDialogLists.Decompose(typeof(List<List<Item>>), out var depth), Is.EqualTo(typeof(Item)));
        Assert.That(depth, Is.EqualTo(2));
        Assert.That(PersistentDialogLists.Compose(typeof(Item), 2), Is.EqualTo(typeof(List<List<Item>>)));
        Assert.That(PersistentDialogLists.Decompose(typeof(Item), out depth), Is.Null);
        Assert.That(depth, Is.Zero);
        Assert.That(PersistentDialogLists.Compose(null!, 1), Is.Null);
        Assert.That(PersistentDialogLists.Compose(typeof(Item), 0), Is.Null);
    }

    [TestCase(false, false, false, true)]   // generated by the dialog only: deep-save
    [TestCase(true, false, false, false)]   // spawned: the map saves it
    [TestCase(false, true, false, false)]   // in a container, caravan, corpse: the holder saves it
    [TestCase(false, false, true, false)]   // world pawn: WorldPawns saves it
    public void ThingIsDeepSavedOnlyWhenNothingElseOwnsIt(bool spawned, bool held, bool worldPawn, bool deep)
    {
        Assert.That(PersistentDialogLists.ExistsOnlyInDialog(spawned, held, worldPawn), Is.EqualTo(deep));
    }
}
