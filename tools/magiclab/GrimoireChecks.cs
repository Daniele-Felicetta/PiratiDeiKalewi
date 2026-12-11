using System;
using System.Linq;
using PryingEyes;

// The two grimoires (Rules/Magic/Grimoire.cs): the dodecahedron drawn on each plate, what a node costs, what it waits for, and the book
// that a floor brings.
static partial class Program
{
    static readonly Grimoire.Book[] Books = { Grimoire.Book.Stregoneria, Grimoire.Book.Arsenale };

    static uint Bits(params int[] nodes)
    {
        uint mask = 0;
        foreach (int i in nodes) mask |= 1u << i;
        return mask;
    }

    static bool Same(int[] found, params int[] wanted) => found.OrderBy(i => i).SequenceEqual(wanted.OrderBy(i => i));

    static void GrimoireChecks()
    {
        var tiers = Enumerable.Range(0, Grimoire.Count).Select(Grimoire.TierOf).ToArray();
        Check(Grimoire.Count == 19 && Grimoire.Outer == 12 && Grimoire.Inner == 6 && Grimoire.FirstInner == Grimoire.Outer
              && Grimoire.Supreme == Grimoire.Count - 1 && tiers.Count(t => t == Grimoire.Tier.Esterno) == 12
              && tiers.Count(t => t == Grimoire.Tier.Interno) == 6 && tiers.Count(t => t == Grimoire.Tier.Supremo) == 1,
            "Nineteen nodes: twelve outer, six inner and the supreme last");
        foreach (var book in Books)
        {
            var nodes = Grimoire.Of(book);
            Check(nodes.Length == Grimoire.Count && Enumerable.Range(0, nodes.Length).All(i => nodes[i].index == i && nodes[i].tier == Grimoire.TierOf(i)),
                "Every node of a book sits at its own index with the tier of that index");
            Check(nodes.All(n => !string.IsNullOrWhiteSpace(n.name) && !string.IsNullOrWhiteSpace(n.effect) && !string.IsNullOrWhiteSpace(n.lore)),
                "Every node has a name, an effect and a line of lore");
            Check(nodes.Select(n => n.name).Distinct().Count() == nodes.Length, "No two nodes of a book share a name");
        }

        // The drawing: the ring of outer nodes, a spoke from each pair of them to an inner node, the inner ring, the supreme in the middle.
        bool inside = true, symmetric = true;
        for (int i = 0; i < Grimoire.Count; i++)
            foreach (int j in Grimoire.Neighbors(i))
            {
                if (j < 0 || j >= Grimoire.Count || j == i) inside = false;
                else if (Array.IndexOf(Grimoire.Neighbors(j), i) < 0) symmetric = false;
            }
        Check(inside, "Every line of the drawing joins two different nodes of the book");
        Check(symmetric, "The lines of the drawing go both ways: when a node touches another, the other touches it");
        Check(Enumerable.Range(0, 12).All(i => Same(Grimoire.Neighbors(i), (i + 11) % 12, (i + 1) % 12, 12 + i / 2)),
            "An outer node touches the two beside it on the ring and one inner node");
        Check(Enumerable.Range(0, 6).All(k => Same(Grimoire.Neighbors(12 + k), 2 * k, 2 * k + 1, 12 + (k + 5) % 6, 12 + (k + 1) % 6, Grimoire.Supreme)),
            "Inner node k touches outer nodes 2k and 2k+1, the two inner nodes beside it and the supreme");
        Check(Same(Grimoire.Neighbors(Grimoire.Supreme), 12, 13, 14, 15, 16, 17), "The supreme touches the six inner nodes and nothing else");

        Check(Grimoire.Has(Bits(5), 5) && !Grimoire.Has(Bits(5), 4) && !Grimoire.Has(uint.MaxValue, -1) && !Grimoire.Has(uint.MaxValue, Grimoire.Count)
              && !Grimoire.Has(uint.MaxValue, 32), "A mask holds one bit per node and nothing outside the book");

        // What a node costs, in points, given what is already taken.
        Check(Grimoire.Price(0, 0) == 1250 && Grimoire.Price(Bits(0, 1, 2), 5) == 2000 && Grimoire.Price(Bits(12, 13), 3) == 1250,
            "An outer node costs 1,250 plus 250 for each outer node already taken");
        Check(Grimoire.Price(0, 12) == 3000 && Grimoire.Price(Bits(0, 12, 13), 14) == 4000 && Grimoire.Price(Bits(0, 1, 2, 3), 15) == 3000,
            "An inner node costs 3,000 plus 500 for each inner node already taken");
        Check(Grimoire.Price(0, Grimoire.Supreme) == 9000 && Grimoire.Price(Bits(Enumerable.Range(0, 18).ToArray()), Grimoire.Supreme) == 9000,
            "The supreme costs 9,000 whatever is already taken");

        // What a node waits for.
        Check(Enumerable.Range(0, 12).All(i => Grimoire.Status(0, i) == Grimoire.Lock.Libero), "An outer node can always be bought");
        Check(Enumerable.Range(0, 6).All(k => Grimoire.Status(0, 12 + k) == Grimoire.Lock.ServeEsterno
                && Grimoire.Status(Bits(2 * k), 12 + k) == Grimoire.Lock.Libero && Grimoire.Status(Bits(2 * k + 1), 12 + k) == Grimoire.Lock.Libero
                && Grimoire.Status(Bits((2 * k + 2) % 12, (2 * k + 3) % 12), 12 + k) == Grimoire.Lock.ServeEsterno),
            "An inner node waits for one of its own two outer nodes, and for no other");
        Check(Grimoire.InnerForSupreme == 4 && Grimoire.Status(Bits(0, 2, 4, 12, 13, 14), Grimoire.Supreme) == Grimoire.Lock.ServonoInterni
              && Grimoire.Status(Bits(0, 2, 4, 6, 12, 13, 14, 15), Grimoire.Supreme) == Grimoire.Lock.Libero,
            "The supreme waits for four inner nodes");
        Check(Enumerable.Range(0, Grimoire.Count).All(i => Grimoire.Status(Bits(i), i) == Grimoire.Lock.Posseduto), "A node already taken reads as taken");

        var witch = Grimoire.Of(Grimoire.Book.Stregoneria);
        string waits = Grimoire.LockText(Grimoire.Book.Stregoneria, 0, 13, Grimoire.Lock.ServeEsterno);
        Check(waits.Contains(witch[2].name) && waits.Contains(witch[3].name), "The lock of an inner node names the two outer nodes it waits for");
        Check(Grimoire.LockText(Grimoire.Book.Arsenale, Bits(12, 13), Grimoire.Supreme, Grimoire.Lock.ServonoInterni).Contains("ne hai 2"),
            "The lock of the supreme says how many inner nodes are already taken");
        Check(Grimoire.LockText(Grimoire.Book.Arsenale, 0, 3, Grimoire.Lock.Libero) == "", "A node that can be bought has no lock text");

        // The book of a floor comes from the floor's seed, the same for every player: over many floors both books come out.
        int witchFloors = 0, floors = 0;
        for (int seed = 0; seed < 500; seed++)
            for (int floor = 1; floor <= 4; floor++) { floors++; if (Grimoire.ForFloor(seed * 7919, floor) == Grimoire.Book.Stregoneria) witchFloors++; }
        double share = (double)witchFloors / floors;
        Console.WriteLine("  (the Libro della Stregoneria comes out on " + witchFloors + " floors of " + floors + ")");
        Check(share > 0.4 && share < 0.6, "Both books come out, each on about half of the floors");
    }
}
