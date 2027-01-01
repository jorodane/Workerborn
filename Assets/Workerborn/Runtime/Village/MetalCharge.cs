using System;

namespace Workerborn
{
    // Sample the charge at world time, even if nobody kept the forge in view.
    // The batch owns the material. This is a phase breakdown, never extra stock.
    internal readonly struct MetalCharge
    {
        private const double Ambient = 20, Peak = 1200, Rise = 36;
        private const double Hot = (Peak - Ambient) / Rise;
        private readonly int splitMask, copperPieces;
        internal readonly int Pieces, Capacity, CopperMl, TinMl;
        internal readonly double Age, Finish, LiquidVolume;
        internal static int WholeSeconds(bool tin) => (int)Math.Ceiling(FinishAt(tin, tin ? 50 : 150));
        internal double Temperature => Math.Min(Peak, Ambient + Rise * Age);
        internal int Melted => CopperMl + TinMl;
        internal bool Complete => Finish > 0 && Age >= Finish;
        internal static double Rate(int pumps) => 1 + pumps / 9d;

        // Exposed area per gram varies as 1 / cube root(mass) for similar
        // shapes. These are gameplay seconds at peak heat for 50 g Sn / 150 g Cu.
        private static double HeatRequired(bool tin, int grams) =>
            (tin ? 6.78 : 23.8) * Math.Pow(grams / (tin ? 50d : 150d), 1d / 3);
        private static double Onset(bool tin) => ((tin ? Handwork.TinPoint : Handwork.CopperPoint) - Ambient) / Rise;

        // Integrate only the temperature surplus above the melting point.
        // The ramp and plateau have closed forms, so long time skips and
        // many tiny updates produce the same amount, down to the last mL.
        private static double Fraction(bool tin, int grams, double age)
        {
            double start = Onset(tin);
            if (age <= start) return 0;
            double heat = age < Hot ? (age - start) * (age - start) / (2 * (Hot - start)) : age - (Hot + start) / 2;
            return Math.Min(1, heat / HeatRequired(tin, grams));
        }

        private static double FinishAt(bool tin, int grams)
        {
            double start = Onset(tin), need = HeatRequired(tin, grams);
            return need < (Hot - start) / 2 ? start + Math.Sqrt(2 * need * (Hot - start)) : (Hot + start) / 2 + need;
        }

        internal bool Tin(int piece) => piece >= copperPieces;
        internal int Fragments(int piece) => (splitMask & (1 << piece)) == 0 ? 1 : Tin(piece) ? 2 : 3;
        internal int Grams(int piece) => (Tin(piece) ? 50 : 150) / Fragments(piece);
        internal double Melt(int piece) => Complete ? 1 : Fraction(Tin(piece), Grams(piece), Age);

        private static int Loaded(WorkOrder order, StationBatch batch)
        {
            var first = order.Steps[0];
            if (batch.index == 0) return batch.amount;
            if (batch.index == 1 && order.Steps[1].Material != null) return first.Limit + batch.amount;
            return first.Limit + (order.Steps[1].Material != null ? order.Steps[1].Limit : 0);
        }

        internal static bool Valid(WorkOrder order, StationBatch batch)
        {
            int count = Loaded(order, batch);
            var first = order.Steps[0];
            int baseMl = Math.Min(count, first.Limit) * first.Volume / first.Limit;
            int copper = first.Material == "copper" ? baseMl : 0;
            int tin = first.Material == "tin" ? baseMl : count > first.Limit ? order.Steps[1].Volume : 0;
            var step = order.Steps[batch.index];
            int Total(string id) => (batch.vessel.Empty ? 0 : batch.vessel.AmountOf(id)) +
                (batch.ladle.Empty ? 0 : batch.ladle.AmountOf(id));
            return batch.splitMask >= 0 && batch.splitMask < (1 << count) &&
                batch.vessel.ml + batch.ladle.ml == copper + tin &&
                Total("copper") == copper && Total("tin") == tin &&
                (step.Material == null || batch.ladle.ml == 0) &&
                (!step.Fan || batch.ladle.ml < copper + tin);
        }

        internal MetalCharge(WorkOrder order, StationBatch batch, double now, float speed)
        {
            this = default;
            var first = order.Steps[0];
            bool bronze = order.Steps[1].Material != null;
            copperPieces = first.Material == "copper" ? first.Limit : 0;
            int tinPieces = bronze ? order.Steps[1].Limit : first.Limit - copperPieces;
            Capacity = first.Volume + (bronze ? order.Steps[1].Volume : 0);
            Pieces = Loaded(order, batch);
            splitMask = batch.splitMask;
            var step = order.Steps[batch.index];
            if (step.Material != null) return;
            for (int i = 0; i < Pieces; i++)
                Finish = Math.Max(Finish, FinishAt(Tin(i), Grams(i)));

            if (!step.Fan) Age = Finish;
            else if (batch.pumps == 0) Age = Math.Max(0, now - batch.started) / speed;
            else if (batch.heatAtPump == 0 && batch.lastPump > batch.started)
                // Older saves only stored a shortened deadline after a stroke.
                Age = Math.Max(0, Finish - (batch.deadline - now) / speed * Rate(batch.pumps));
            else Age = batch.heatAtPump + Math.Max(0, now - batch.lastPump) / speed * Rate(batch.pumps);

            // Keep sub-mL changes visible. Only whole mL of each component can
            // enter the ladle, regardless of how many pieces they came from.
            double copper = 0, tin = 0;
            for (int i = 0; i < Pieces; i++)
                if (Tin(i)) tin += Melt(i);
                else copper += Melt(i);
            if (copperPieces > 0) copper = first.Volume * copper / copperPieces;
            if (tinPieces > 0) tin = (bronze ? order.Steps[1].Volume : first.Volume) * tin / tinPieces;
            LiquidVolume = copper + tin;
            CopperMl = (int)copper;
            TinMl = (int)tin;
        }

        // Pick up only molten components. In bronze the tin melts well before
        // the copper. Both must end up in the shared ladle before casting.
        internal bool Scoop(ref StationBatch batch, int amount)
        {
            int cu = CopperMl - batch.ladle.AmountOf("copper"), sn = TinMl - batch.ladle.AmountOf("tin");
            if (amount <= 0 || amount > cu + sn || cu < 0 || sn < 0) return false;
            var liquid = Metals(cu, sn);
            var portion = liquid.Take(amount);
            int remainingCu = batch.vessel.AmountOf("copper") - portion.AmountOf("copper");
            int remainingSn = batch.vessel.AmountOf("tin") - portion.AmountOf("tin");
            if (!VesselTransfer.Move(ref portion, ref batch.ladle, Capacity, amount)) return false;
            batch.vessel = Metals(remainingCu, remainingSn);
            return true;

            static VesselContents Metals(int copper, int tin) => VesselContents.Mix(new[]
            {
                new VesselContents { id = "copper", ml = copper }, new VesselContents { id = "tin", ml = tin }
            });
        }
    }
}
