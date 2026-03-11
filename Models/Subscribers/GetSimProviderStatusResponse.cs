namespace teltripAPI.Models.Subscribers
{
    public class GetSimProviderStatus
    {
        public int simId { get; set; }
        public string status { get; set; }
        public DateTime start { get; set; }
        public string profileType { get; set; }
        public string statusModification { get; set; }
        public DateTime? end { get; set; }
    }

    public class GetSimProviderStatusResponse
    {
        public Status status { get; set; }
        public List<GetSimProviderStatus> getSimProviderStatus { get; set; }
    }

    public class Status
    {
        public int code { get; set; }
        public string msg { get; set; }
    }
}
