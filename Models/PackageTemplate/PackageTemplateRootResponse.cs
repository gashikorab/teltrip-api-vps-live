namespace teltripAPI.Models.PackageTemplate
{
    public class PackageTemplateRootResponse
    {
        public TemplateList listPrepaidPackageTemplate { get; set; }
        public StatusCodeReponse status { get; set; }

        public class TemplateList
        {
            public List<PackageTemplateDto> template { get; set; }
        }

    }
}
