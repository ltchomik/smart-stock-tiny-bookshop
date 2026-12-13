using System;
using System.Collections.Generic;
using System.Linq;
using Core.Genre;
using Gameplay.InventorySystem;
using Gameplay.StockingScreen;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SmartStock;

// Runs synchronously on Unity's main thread. Use the game's own book transfers
// so titles, storage, shelf counts and the visible book objects stay together.
internal static class AutoFill
{
    public static string Apply(StockingScreen screen, PanelData plan)
    {
        try
        {
            if (!screen || !screen.isActiveAndEnabled || !screen.loadedTemplate ||
                (screen.stockingScreenLoadedToggle && !screen.stockingScreenLoadedToggle.on))
                return "Wait for the stocking screen to finish loading.";
            var slots = ReadSlots(plan.Capacity);
            int[] before = ReadLayout(slots);
            Verify(before, plan.Current, plan.Available);
            var after = ShelfPlan.Build(before, plan.Target, plan.Available);
            if (before.SequenceEqual(after)) return null;
            try
            {
                Move(slots, before, after);
                CheckResult(slots, after, plan.Target, plan.Available);
            }
            catch (Exception error)
            {
                Plugin.Logger.LogWarning("Stocking interrupted: " + error);
                // Only reverse coherent, ordinary transfers. Never force inventory counters.
                int[] partial = ReadLayout(slots);
                Verify(partial, null, plan.Available);
                Move(slots, partial, before);
                CheckResult(slots, before, plan.Current, plan.Available);
                screen.CheckIfSelectedGenreEmpty();
                return "Fill stopped. Original counts restored.";
            }
            screen.CheckIfSelectedGenreEmpty();
            Plugin.Logger.LogInfo($"Applied recommendation at {plan.Location}: " +
                $"{string.Join(",",plan.Current)} -> {string.Join(",",plan.Target)}. " +
                $"Verified {slots.Count} slots and unchanged totals by genre ({string.Join(",",plan.Available)}).");
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning("Cannot complete shelf fill: " + ex);
            return "Fill stopped. Check the shelves before retrying.";
        }
    }

    private static List<BookInShelf> ReadSlots(int capacity)
    {
        var slots = new List<BookInShelf>(capacity);
        var seen = new HashSet<IntPtr>();
        var shelves = Object.FindObjectsByType<Shelf>(FindObjectsSortMode.InstanceID);
        foreach (var shelf in shelves)
        {
            if (!shelf || !shelf.isActiveAndEnabled || !shelf.BooksSetup) continue;
            var books = shelf.BooksInShelf;
            if (books == null || books.Count == 0) continue;
            var owner = shelf.bookshelf;
            if (!owner || !owner.Interactable)
                throw new InvalidOperationException("Bookshelf is not interactive.");
            if (books.Count != shelf.Capacity || !seen.Add(shelf.ShelfData.Pointer))
                throw new InvalidOperationException("Shelf layout is still changing.");
            for (int index = 0; index < books.Count; ++index)
            {
                var book = books[index];
                if (book == null || book.Index != index || book.shelf != shelf)
                    throw new InvalidOperationException("Book slot changed.");
                slots.Add(book);
            }
        }
        if (slots.Count != capacity)
            throw new InvalidOperationException($"Found {slots.Count} live slots for {capacity} capacity.");
        return slots;
    }

    private static int[] ReadLayout(List<BookInShelf> slots) =>
        slots.Select(b => (int)b.Genre).ToArray();

    private static void Verify(int[] layout, int[] expected, int[] owned)
    {
        var counts = new int[7];
        foreach (int genre in layout) if (genre != (int)Genre.None) counts[genre]++;
        var inventory = Inventory.Instance;
        var shelves = inventory.ShelfManagerInstance;
        if (shelves.totalCapacity._value != layout.Length || shelves.totalBooksInShop._value != counts.Sum() ||
            (expected != null && !counts.SequenceEqual(expected)))
            throw new InvalidOperationException("Shelf totals changed.");
        for (int g = 0; g < 7; ++g)
            if (shelves.InShelves[g]._value != counts[g] || inventory.Storage[g]._value < 0 ||
                inventory.Storage[g]._value + counts[g] != owned[g])
                throw new InvalidOperationException($"Inventory mismatch for {(Genre)g}.");
    }

    private static void CheckResult(List<BookInShelf> slots, int[] desired, int[] counts, int[] owned)
    {
        var result = ReadLayout(slots);
        if (!result.SequenceEqual(desired)) throw new InvalidOperationException("Unexpected slot layout.");
        Verify(result, counts, owned);
    }

    private static void Move(List<BookInShelf> slots, int[] from, int[] to)
    {
        for (int i = 0; i < from.Length; ++i)
            if (from[i] != to[i] && from[i] >= 0)
                Transfer(slots[i], (Genre)from[i], Genre.None);
        for (int i = 0; i < from.Length; ++i)
            if (from[i] != to[i] && to[i] >= 0)
                Transfer(slots[i], Genre.None, (Genre)to[i]);
    }

    private static void Transfer(BookInShelf book, Genre from, Genre to)
    {
        if (book.Genre != from || !book.shelf.bookshelf.Interactable)
            throw new InvalidOperationException("Slot is no longer available.");
        var result = book.SetGenre(to);
        if ((int)result != 0 || book.Genre != to)
            throw new InvalidOperationException($"Game refused {from} to {to} ({result}).");
    }
}
