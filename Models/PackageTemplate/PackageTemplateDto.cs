namespace teltripAPI.Models.PackageTemplate
{
    public class PackageTemplateDto
    {
        public int prepaidpackagetemplateid { get; set; }
        public string prepaidpackagetemplatename { get; set; }
        public string userUiName { get; set; }
        public long databyte { get; set; }
        public int perioddays { get; set; }
        public double cost { get; set; }
        public bool deleted { get; set; } = false;

        public LocationZone rdbLocationZones { get; set; }

        public class LocationZone
        {
            public int locationzoneid { get; set; }
            public string locationzonename { get; set; }
        }
    }

}
