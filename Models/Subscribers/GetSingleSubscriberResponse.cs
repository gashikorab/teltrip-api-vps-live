namespace teltripAPI.Models.Subscribers
{
    public class GetSingleSubscriberResponse
    {
        public StatusCodeReponse status { get; set; }
        public SingleSubscriber getSingleSubscriber { get; set; }
    }

    public class SingleSubscriber
    {
        public int accountId { get; set; }
    }
}
