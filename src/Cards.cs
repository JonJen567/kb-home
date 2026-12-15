// KB.Home: how hard the graphics card works and how warm it is, for cards of every make.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

// Measured the way Task Manager does it: which share of the time since last time the busiest part of a card worked. Windows keeps
// these numbers itself, so nothing of the maker's is needed. The places below are those of the structures in Windows' d3dkmthk.h
// in a 64-bit program, read from Microsoft's own description of them.
static class Cards
{
    const int Size = 808, Asked = 800, Answer = 24;   // of D3DKMT_QUERYSTATISTICS
    const int OfCard = 0, OfPart = 5;                  // what is asked for
    const int Kind = 15, State = 62;                   // D3DKMT_ADAPTERTYPE and D3DKMT_ADAPTER_PERFDATA
    const double Second = 1e7;                         // Windows counts in steps of 100 ns

    [StructLayout(LayoutKind.Sequential)] struct List { public uint Count; public IntPtr All; }
    [StructLayout(LayoutKind.Sequential)] struct Entry { public uint Handle; public int Low, High, Sources, Precise; }
    [StructLayout(LayoutKind.Sequential)] struct Query { public uint Handle; public int What; public IntPtr Answer; public int Size; }
    [StructLayout(LayoutKind.Sequential)] struct Door { public int Low, High; public uint Handle; }
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref List list);
    [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref Door door);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query query);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryStatistics([In, Out] byte[] query);

    class Card { public int Low, High; public long[] Worked; }
    static List<Card> cards;
    static long before, looked;
    static Card busiest;
    static bool lost;   // one that was there does not answer any more
    static int most;    // how many there were. The search can come while a driver is still being installed, so it goes on until all are back

    // Looked for once. After an update of its driver a card has another number, so when one does not answer they are looked for again.
    static List<Card> All
    {
        get
        {
            long now = Stopwatch.GetTimestamp();
            if (cards == null || (cards.Count == 0 || lost) && now - looked > 30 * Stopwatch.Frequency)
            {
                looked = now;
                // Only when there are more than now: for new ones the first reading has no answer.
                List<Card> found = Find();
                if (cards == null || found.Count > cards.Count) { before = 0; busiest = null; cards = found; }
                most = Math.Max(most, cards.Count); lost = cards.Count < most;
            }
            return cards;
        }
    }
    static bool had;
    public static bool Any { get { return had |= All.Count > 0; } }   // a widget does not vanish while a driver is being updated

    static List<Card> Find()
    {
        var found = new List<Card>();
        if (IntPtr.Size != 8) return found;
        IntPtr room = IntPtr.Zero;
        try
        {
            var list = new List();
            if (D3DKMTEnumAdapters2(ref list) != 0 || list.Count == 0) return found;
            int size = Marshal.SizeOf(typeof(Entry));
            list.All = room = Marshal.AllocHGlobal(size * (int)list.Count);
            if (D3DKMTEnumAdapters2(ref list) != 0) return found;
            for (int i = 0; i < list.Count; i++)
            {
                var one = (Entry)Marshal.PtrToStructure(room + i * size, typeof(Entry));
                byte[] kind = Ask(one.Handle, Kind, 4);
                D3DKMTCloseAdapter(ref one.Handle);
                if (kind == null || (kind[0] & 1) == 0 || (kind[0] & 4) != 0) continue;   // one that only shows pictures, or only exists as a program
                var card = new Card { Low = one.Low, High = one.High };
                byte[] about = Numbers(card, OfCard, 0);
                int parts = about == null ? 0 : BitConverter.ToInt32(about, Answer + 4);
                if (parts <= 0 || parts > 256 || !Enumerable.Range(0, parts).Any(p => Numbers(card, OfPart, p) != null)) continue;
                card.Worked = new long[parts];
                found.Add(card);
            }
        }
        catch (EntryPointNotFoundException) { }   // a Windows from before 2018
        finally { Marshal.FreeHGlobal(room); }
        return found;
    }

    // In percent, and in degrees. -1 and 0 when it is not known.
    public static void Read(out double work, out uint heat)
    {
        work = -1; heat = 0;
        if (All.Count == 0) return;
        long now = Stopwatch.GetTimestamp();
        double time = before == 0 ? 0 : (now - before) * Second / Stopwatch.Frequency;
        before = now;
        double most = 0;
        foreach (Card card in cards.ToList())
        {
            bool answered = false;
            for (int part = 0; part < card.Worked.Length; part++)
            {
                byte[] numbers = Numbers(card, OfPart, part);
                if (numbers == null) continue;
                answered = true;
                long worked = BitConverter.ToInt64(numbers, Answer), more = worked - card.Worked[part];
                card.Worked[part] = worked;
                if (time > 0 && more / time > most) { most = more / time; busiest = card; }
            }
            if (!answered) { cards.Remove(card); lost = true; if (busiest == card) busiest = null; }
        }
        if (cards.Count == 0 || time <= 0) return;
        work = Math.Min(100, 100 * most);
        // Only the card that works is asked how warm it is: asking could wake the other one in a laptop.
        if (busiest != null && most > 0) heat = Heat(busiest);
    }

    static byte[] Numbers(Card card, int what, int part)
    {
        var query = new byte[Size];
        BitConverter.GetBytes(what).CopyTo(query, 0);
        BitConverter.GetBytes(card.Low).CopyTo(query, 4);
        BitConverter.GetBytes(card.High).CopyTo(query, 8);
        BitConverter.GetBytes(part).CopyTo(query, Asked);
        return D3DKMTQueryStatistics(query) == 0 ? query : null;
    }

    static uint Heat(Card card)
    {
        var door = new Door { Low = card.Low, High = card.High };
        if (D3DKMTOpenAdapterFromLuid(ref door) != 0) return 0;
        byte[] state = Ask(door.Handle, State, 64);
        D3DKMTCloseAdapter(ref door.Handle);
        uint tenths = state == null ? 0 : BitConverter.ToUInt32(state, 56);
        return tenths > 1500 ? 0 : (tenths + 5) / 10;   // no card is that warm: the driver does not know
    }

    static byte[] Ask(uint handle, int what, int size)
    {
        IntPtr room = Marshal.AllocHGlobal(size);
        try
        {
            var answer = new byte[size];
            Marshal.Copy(answer, 0, room, size);
            var query = new Query { Handle = handle, What = what, Answer = room, Size = size };
            if (D3DKMTQueryAdapterInfo(ref query) != 0) return null;
            Marshal.Copy(room, answer, 0, size);
            return answer;
        }
        finally { Marshal.FreeHGlobal(room); }
    }
}
