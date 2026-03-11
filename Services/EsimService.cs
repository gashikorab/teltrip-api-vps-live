using RestSharp;
using Serilog;
using System.ComponentModel.Design.Serialization;
using teltripAPI.Models;
using teltripAPI.Models.Order;
using teltripAPI.Models.PackageTemplate;
using teltripAPI.Models.ResellerAccount;
using teltripAPI.Models.Subscribers;
using static teltripAPI.Models.ResellerAccount.ResellerAccountResponse;
using static teltripAPI.Models.SubscriberPackageResponse;

namespace teltripAPI.Services
{
    public class EsimService
    {
        private readonly RestClient _client;
        private readonly IMailService _emailService;
        private readonly int _accountId = 3408;
        private readonly int _secondAccountId = 3420; //shopifyId

        public EsimService(IMailService emailService)
        {
            _client = new RestClient(new RestClientOptions(AppConfigurations.ESIMVaultAPI));
            _emailService = emailService;
        }

        public async Task<List<PackageTemplateDto>> GetAllTemplatesAsync()
        {
            var request = new RestRequest("", Method.Post);
            request.AddJsonBody(new
            {
                listPrepaidPackageTemplate = new { }
            });

            var response = await _client.ExecuteAsync<PackageTemplateRootResponse>(request);

            if (response.IsSuccessful && response.Data != null)
            {
                return response.Data.listPrepaidPackageTemplate.template;
            }

            throw new Exception($"API call failed: {response.ErrorMessage}");
        }


        public async Task<List<PackageItem>> CheckBalanceByOrIccidImsiAsync(string code)
        {
            try
            {
                var data = await CheckBalanceByImsiAsync(code);
                return data;
            }
            catch
            {
                //
            }

            try
            {
                var data = await CheckBalanceByICCIDAsync(code);
                return data;
            }
            catch(Exception ex)
            {
                throw new Exception(ex.Message);
            }

            throw new Exception("Subscriber not found!");
        }

        public async Task<List<PackageItem>> CheckBalanceByImsiAsync(string code)
        {
            var request = new RestRequest("", Method.Post);

            request.AddJsonBody(new
            {
                listSubscriberPrepaidPackages = new
                {
                    imsi = code
                }
            });

            var response = await _client.ExecuteAsync<SubscriberPackageResponse>(request);

            if (response.IsSuccessful && response.Data != null)
                if (response.Data.status.code == 0)
                    return response.Data.listSubscriberPrepaidPackages.packages;
                else
                    throw new Exception(response.Data.status.msg);
            else
                throw new Exception("❌ API call failed: " + response.ErrorMessage);
        }

        public async Task<List<PackageItem>> CheckBalanceByICCIDAsync(string code)
        {
            var request = new RestRequest("", Method.Post);

            request.AddJsonBody(new
            {
                listSubscriberPrepaidPackages = new
                {
                    iccid = code
                }
            });

            var response = await _client.ExecuteAsync<SubscriberPackageResponse>(request);

            if (response.IsSuccessful && response.Data != null)
                if (response.Data.status.code == 0)
                    return response.Data.listSubscriberPrepaidPackages.packages;
                else
                    throw new Exception(response.Data.status.msg);
            else
                throw new Exception("❌ API call failed: " + response.ErrorMessage);
        }

        public async Task<int?> GetSubscriberIdByEmailAsync(string email, string phoneNumber = "")
        {
            var listRequest = new RestRequest("", Method.Post);
            listRequest.AddJsonBody(new
            {
                listSubscriber = new
                {
                    accountId = _accountId
                }
            });

            var listResponse = await _client.ExecuteAsync<SubscriberListResponse>(listRequest);

            if (listResponse.IsSuccessful && listResponse.Data != null)
            {
                var existing = listResponse.Data.listSubscriber.subscriberList
                    .FirstOrDefault(x => string.Equals(x.email, email, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    return existing.subscriberId;
                }
            }

            return null;

        }

        public async Task<AffectPackageResponse.AffectResult> AssignPackageToSubscriberAsync(
            long packageTemplateId,
            string email,
            string phoneNumber,
            int? subscriberId)
        {
            var request = new RestRequest("", Method.Post);

            var accountForSubs = subscriberId != null ? (int?)null : _accountId;
            var subscriber = subscriberId != null ? new { subscriberId } : null;

            request.AddJsonBody(new
            {
                affectPackageToSubscriber = new
                {
                    packageTemplateId,
                    accountForSubs,
                    subscriber
                }
            });

            var response = await _client.ExecuteAsync<AffectPackageResponse>(request);

            if (response.IsSuccessful && response.Data != null)
            {
                if (response.Data.status.code == 0)
                {
                    if(subscriberId == null)
                    {
                        try
                        {
                            await _emailService.SendWelcomeEmailAsync(email, response.Data.affectPackageToSubscriber);
                        }
                        catch(Exception ex)
                        {
                            Log.Error($"Error sending SendWelcomeEmailAsync {ex.Message}");
                        }
                        await UpdateSubscriberContactInfoAsync(response.Data.affectPackageToSubscriber.subscriberId, email, phoneNumber);
                    }
                    else
                    {
                        try
                        {
                            await _emailService.SendTopupConfirmationEmailAsync(email, response.Data.affectPackageToSubscriber);
                        }
                        catch(Exception ex)
                        {
                            //
                            Log.Error($"Error sending SendTopupConfirmationEmailAsync {ex.Message}");
                        }
                    }

                    await TransferSubscriberAsync(response.Data.affectPackageToSubscriber.iccid,_secondAccountId);

                    return response.Data.affectPackageToSubscriber;
                }
                else
                {
                    var message = $"❌ Third-party API error:\nCode: {response.Data.status.code}\nMessage: {response.Data.status.msg}\nEmail: {email}\nPackageTemplateId: {packageTemplateId}";
                    await NotifySupportAsync("Third-Party API Failure - eSIM Assignment", message);
                    throw new Exception(response.Data.status.msg);
                }
            }

            string internalError = response.ErrorMessage ?? "No response from API.";
            var internalMessage = $"❌ Internal API failure:\nError: {internalError}\nEmail: {email}\nPackageTemplateId: {packageTemplateId}";

            await NotifySupportAsync("Internal API Failure - eSIM Assignment", internalMessage);
            throw new Exception("❌ API call failed: " + internalError);
        }

        public async Task<bool> TransferSubscriberAsync(string iccid, int newAccountId)
        {
            var lookupRequest = new RestRequest("", Method.Post);
            lookupRequest.AddJsonBody(new
            {
                getSingleSubscriber = new
                {
                    iccid = iccid,
                    withSimInfo = true
                }
            });

            var lookupResponse = await _client.ExecuteAsync<GetSingleSubscriberResponse>(lookupRequest);
            if (!lookupResponse.IsSuccessful)
                return false;

            int srcAccountId = (int)lookupResponse.Data.getSingleSubscriber.accountId;

            var transferRequest = new RestRequest("", Method.Post);
            transferRequest.AddJsonBody(new
            {
                moveSubscriberRangeToAccount = new
                {
                    srcAccountId,
                    destAccount = newAccountId,
                    rangeStart = iccid,
                    rangeEnd = iccid,
                    rangeType = "ICCID"
                }
            });

            var transferResponse = await _client.ExecuteAsync(transferRequest);

            return transferResponse.IsSuccessful;
        }

        public async Task<int> GetSubscriberAccount(int subId)
        {
            var lookupRequest = new RestRequest("", Method.Post);
            lookupRequest.AddJsonBody(new
            {
                getSingleSubscriber = new
                {
                    subscriberId = subId
                }
            });

            var lookupResponse = await _client.ExecuteAsync<GetSingleSubscriberResponse>(lookupRequest);
            if (!lookupResponse.IsSuccessful)
                return 0;

            int srcAccountId = (int)lookupResponse.Data.getSingleSubscriber.accountId;

            return srcAccountId;

        }


        private async Task NotifySupportAsync(string subject, string body)
        {
            string supportEmail = "support@teltrip.com";

            try
            {
                await _emailService.SendEmailAsync(supportEmail, subject, body, isHtml: false);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send support notification: {ex.Message}");
            }
        }
        public async Task<bool> UpdateSubscriberContactInfoAsync(int subscriberId, string email, string phoneNumber, string note = "")
        {
            var request = new RestRequest("", Method.Post);

            request.AddJsonBody(new
            {
                modifySubscriberContactInfo = new
                {
                    subscriber = new
                    {
                        subscriberId
                    },
                    mail = email,
                    phone = phoneNumber
                }
            });

            var response = await _client.ExecuteAsync(request);

            if (response.IsSuccessful)
            {
                Console.WriteLine("✅ Subscriber contact info updated successfully.");
                return true;
            }
            else
            {
                Console.WriteLine("❌ Failed to update subscriber contact info: " + response.ErrorMessage);
                return false;
            }
        }


        public async Task<Subscriber?> GetSubscriberByEmailAsync(string email, int accountId)
        {
            var request = new RestRequest("", Method.Post);
            request.AddJsonBody(new
            {
                listSubscriber = new
                {
                    accountId = accountId
                }
            });

            var response = await _client.ExecuteAsync<SubscriberListResponse>(request);

            if (response.IsSuccessful && response.Data != null)
            {

                if(response.Data.status.code == 0)
                {
                    try
                    {
                        return response.Data.listSubscriber.subscriberList
                        .FirstOrDefault(x => string.Equals(x.email, email, StringComparison.OrdinalIgnoreCase)) ?? null;
                    }
                    catch
                    {
                        return null;
                    }
                }
                else
                {
                    throw new Exception("Failed to get subscribers");
                }
                
            }

            throw new Exception("❌ Failed to get subscribers: " + response.ErrorMessage);
        }


        public async Task<List<int>> GetAccountsByResellerAsync(int resellerId)
        {
            var request = new RestRequest("", Method.Post);
            request.AddJsonBody(new
            {
                listResellerAccount = new
                {
                    resellerId = resellerId
                }
            });

            var response = await _client.ExecuteAsync<ResellerAccountResponse>(request);

            if (response.IsSuccessful)
            {
                if(response.Data.status.code == 0)
                {
                    var accounts = new List<int>();

                    var resellers = response.Data.listResellerAccount.reseller;

                    foreach (var reseller in resellers)
                    {
                        foreach (var account in reseller.account)
                        {
                            accounts.Add((int)account.id);
                        }
                    }

                    return accounts;
                }
                else
                {
                    throw new Exception(response.Data.status.msg);
                }

                
            }

            throw new Exception("❌ Failed to get accounts: " + response.ErrorMessage);
        }

        public async Task<bool> DidUserDeleteOrDisableESim(long simId)
        {
            try
            {
                var list = await GetSimStatusList(simId);

                var latestStatus = list
                .OrderByDescending(s => s.start)
                .FirstOrDefault();

                if (latestStatus != null)
                {
                    return latestStatus.status == "Delete";
                }

                return false;



            }
            catch
            {
                return false;
            }
        }

        public async Task<List<GetSimProviderStatus>> GetSimStatusList(long simId)
        {
            var request = new RestRequest("", Method.Post);
            request.AddJsonBody(new
            {
                getSimProviderStatus = simId
            });

            var response = await _client.ExecuteAsync<GetSimProviderStatusResponse>(request);

            if(response.IsSuccessful && response.Data != null)
            {
                if (response.Data.status.code == 0)
                {
                    return response.Data.getSimProviderStatus;
                }
            }

            throw new Exception("Failed to get status");
        } 
    }
}
