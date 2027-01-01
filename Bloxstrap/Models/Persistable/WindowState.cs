namespace Bloxstrap.Models.Persistable
{
    public class WindowState
    {
        public double Width { get; set; }

        public double Height { get; set; }

        // Distinguish a manually chosen size from the previous shell's fixed default.
        public bool AdaptiveLayout { get; set; }

        public double Left { get; set; }

        public double Top { get; set; }
    }
}
