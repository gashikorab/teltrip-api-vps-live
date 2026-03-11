namespace teltripAPI.Models.Subscribers
{
    public class Subscriber
    {
        public int subscriberId { get; set; }
        public string email { get; set; }
        public string imsi { get; set; }
        public string iccid { get; set; }
        public SubscriberSim sim { get; set; }
        public List<ImsiList> imsiList { get; set; }
    }

    public class SubscriberSim
    {
        public long id { get; set; }
    }

    public class ImsiList 
    {
        public int id { get; set; }
        public int subcriberId { get; set; }
        public string imsi { get; set; }
        public string iccid { get; set; }
    }

    public class SubscriberListResponse
    {
        public SubscriberWrapper listSubscriber { get; set; }
        public StatusCodeReponse status { get; set; }

        public class SubscriberWrapper
        {
            public List<Subscriber> subscriberList { get; set; }
        }
    }

    public class CreateSubscriberResponse
    {
        public CreateSubscriberResult createSubscriber { get; set; }

        public class CreateSubscriberResult
        {
            public int subscriberId { get; set; }
            public string iccid { get; set; }
            public string imsi { get; set; }
        }
    }

}
