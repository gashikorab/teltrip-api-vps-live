using System.Security.Principal;

namespace teltripAPI.Models.ResellerAccount
{
    public class ResellerAccountResponse
    {
        public StatusCodeReponse status { get; set; }
        public ListResellerAccount listResellerAccount { get; set; }

        public class Reseller
        {
            public int id { get; set; }
            public string name { get; set; }
            public List<Account> account { get; set; }
        }

        public class Account
        {
            public int id { get; set; }
            public string name { get; set; }
            public double balance { get; set; }
            public bool packageOnly { get; set; }
        }

        public class ListResellerAccount
        {
            public List<Reseller> reseller { get; set; }
        }
    }
}
