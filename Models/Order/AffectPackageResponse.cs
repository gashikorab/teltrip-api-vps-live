namespace teltripAPI.Models.Order
{
    public class AffectPackageResponse
    {
        public AffectResult affectPackageToSubscriber { get; set; }
        public StatusCode status { get; set; }

        public class AffectResult
        {
            public int subscriberId { get; set; }
            public string iccid { get; set; }
            public string imsi { get; set; }
            public string activationCode { get; set; }
            public string urlQrCode { get; set; }
            public string smdpServer { get; set; }
        }

        public class StatusCode
        {
            public int code { get; set; }
            public string msg { get; set; }
        }
    }
}