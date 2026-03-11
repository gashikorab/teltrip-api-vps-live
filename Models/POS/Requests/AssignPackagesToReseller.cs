namespace teltripAPI.Models.POS.Requests
{
    public class AssignPackagesToReseller
    {
        public List<PackageAdjustedValue> Packages { get; set; }
        public int ResellerId { get; set; }
    }
}
