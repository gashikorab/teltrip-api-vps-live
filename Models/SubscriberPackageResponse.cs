namespace teltripAPI.Models
{
    public class SubscriberPackageResponse
    {
        public PackageList listSubscriberPrepaidPackages { get; set; }
        public StatusObject status { get; set; }

        public class PackageList
        {
            public List<PackageItem> packages { get; set; }
        }

        public class StatusObject
        {
            public int code { get; set; }
            public string msg { get; set; }
        }

        public class PackageItem
        {
            public PackageTemplate packageTemplate { get; set; }
            public long subscriberprepaidpackageid { get; set; }
            public int subscriberid { get; set; }
            public long pckdatabyte { get; set; }
            public long useddatabyte { get; set; }
            public double? pckdatagb { get; set; }
            public double? useddatagb { get; set; }
            public double? usedpercentage { get; set; }
            public bool active { get; set; }
            public DateTime? tsexpirationutc { get; set; }
            public string imsi { get; set; } = string.Empty;
            public string? shopifyEsimUrl { get; set; }
        }

        public class PackageTemplate
        {
            public int prepaidpackagetemplateid { get; set; }
            public string prepaidpackagetemplatename { get; set; }
        }
    }

}
