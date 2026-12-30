using System;

namespace StoneMatcher
{
    public static class StoneStatus
    {
        public const string Unassigned     = "Unassigned";
        public const string Matched        = "Matched";
        public const string Review         = "Review";          // matched, but another size was also within tolerance
        public const string Missing        = "Missing";         // linked object no longer in the document
        public const string OutOfTolerance = "OutOfTolerance";  // linked object re-measures outside tolerance
        public const string Placed         = "Placed";          // consumed by a MatrixGold gem in the design (SM_SyncGems)
        public const string NoStock        = "NoStock";         // object-only: gem with no available stone left
    }

    /// <summary>One physical stone slot from the CSV (Qty is expanded to one entry per stone).</summary>
    public class StoneEntry
    {
        public string Id = "";
        public string Shape = "";
        public double Length, Width, Depth;      // mm, Length >= Width
        public bool DepthEstimated;              // true when depth came from a shape preset

        public Guid ObjectId = Guid.Empty;       // linked scan
        public double MeasuredLength, MeasuredWidth, MeasuredDepth; // mm
        public string Status = StoneStatus.Unassigned;
        public string Note = "";

        public bool IsAssigned => ObjectId != Guid.Empty;

        public void ClearAssignment()
        {
            ObjectId = Guid.Empty;
            MeasuredLength = MeasuredWidth = MeasuredDepth = 0;
            Status = StoneStatus.Unassigned;
            Note = "";
        }

        public bool SameSizeAs(StoneEntry o)
        {
            const double e = 1e-6;
            return Math.Abs(Length - o.Length) < e && Math.Abs(Width - o.Width) < e &&
                   Math.Abs(Depth - o.Depth) < e &&
                   string.Equals(Shape, o.Shape, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>A measured scan waiting to be matched (all values in mm).</summary>
    public class ScanItem
    {
        public Guid ObjectId;
        public double L, W, D;
        public bool TableFound;
        public double Fill;              // outline area / (L x W): ~0.785 round, ~1.0 square
        public int Entry = -1;
        public bool Review;
        public string Note = "";
    }
}
