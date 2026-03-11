using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using System.Runtime.InteropServices;
using teltripAPI.Models.Shopify;
using teltripAPI.Models.Subscribers;
using teltripAPI.Repository.Packages;
using teltripAPI.Repository.POS;
using teltripAPI.Services;
using static teltripAPI.Models.SubscriberPackageResponse;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PackageTemplatesController : ControllerBase
    {

        EsimService _esimService;
        ShopifyService _shopifyService;
        POSPackageRepository _packageRepository;

        public PackageTemplatesController(EsimService esimService, ShopifyService shopifyService, POSPackageRepository packageRepository)
        {
            _esimService = esimService;
            _shopifyService = shopifyService;
            _packageRepository = packageRepository;
        }

        #region
        //[HttpGet("syncPackageTemplates")]
        //public async Task<IActionResult> SyncPackageTemplates()
        //{
        //    var templates = await _esimService.GetAllTemplatesAsync();

        //    var shopifyCollections = await _shopifyService.GetCustomCollectionsAsync();

        //    var collectionMap = shopifyCollections.ToDictionary(c => c.Title, c => c);


        //    if (!templates.Any())
        //        return NotFound("No templates found.");


        //    foreach(var template in templates)
        //    {
        //        var title = template.rdbLocationZones.locationzonename;

        //        await Task.Delay(500);

        //        var product = await _shopifyService.CreateProductAsync(template.prepaidpackagetemplatename, template.userUiName, "Teltrip", "eSIM", new List<string> { template.rdbLocationZones.locationzonename }, template.prepaidpackagetemplateid.ToString(),template.cost.ToString("F2"));

        //        if (collectionMap.TryGetValue(title, out var collection))
        //        {
        //            await Task.Delay(500);
        //            await _shopifyService.AssignProductToCollectionAsync(product.Id, collection.Id);
        //        }
        //        else
        //        {
        //            await Task.Delay(500);
        //            var newCollectionId = await _shopifyService.CreateCustomCollectionAsync(template.rdbLocationZones.locationzonename);

        //            await Task.Delay(500);
        //            await _shopifyService.AssignProductToCollectionAsync(product.Id, newCollectionId);

        //            collectionMap[title] = new ShopifyCustomCollection
        //            {
        //                Id = newCollectionId,
        //                Title = title
        //            };
        //        }

        //    }


        //    return Ok(shopifyCollections);
        //}
        #endregion
        [HttpGet("getBilanceIMSIICCID")]
        public async Task<IActionResult> GetBilanceIMSI(string code)
        {
            try
            {
                var response = await _esimService.CheckBalanceByOrIccidImsiAsync(code);

                PackageRepository packageRepository = new PackageRepository();

                var newList = response.Select(async item => new 
                {
                    item.packageTemplate,
                    item.pckdatabyte,
                    item.useddatabyte,
                    item.active,
                    item.tsexpirationutc,
                    pckdatagb = Math.Round(item.pckdatabyte / 1024d / 1024d / 1024d, 2),
                    useddatagb = Math.Round(item.useddatabyte / 1024d / 1024d / 1024d, 2),
                    usedpercentage = Math.Round((double)item.useddatabyte / item.pckdatabyte * 100, 2),
                    shopifyEsimUrl = await packageRepository.GetProductLinkByPackageId(item.packageTemplate.prepaidpackagetemplateid),
                    validity = await packageRepository.GetValidity(item.packageTemplate.prepaidpackagetemplateid)
                }).ToList();


                return Ok(newList);
            }
            catch(Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("/v2/getBilanceIMSIICCID")]
        public async Task<IActionResult> GetBilanceIMSI([FromQuery] string code, int accountId)
        {
            try
            {
                var response = await _esimService.CheckBalanceByOrIccidImsiAsync(code);

                PackageRepository packageRepository = new PackageRepository();

                List<int> validAccounts =
                [
                    3429,    3432,
                    3438,    3435, 3973
                ];

                List<object> packageItems = [];

                if(!response.Any()) return StatusCode(500, "Not found!");

                foreach (var item in response) 
                {
                    if (item.active == false) continue;

                    var account_Id = await _esimService.GetSubscriberAccount(item.subscriberid);

                    if (!validAccounts.Contains(account_Id))
                    {
                        return StatusCode(500, "Not found!");
                    }

                    var adjustedValue = Convert.ToDouble(await _packageRepository.GetPackageAdjustedValue(item.packageTemplate.prepaidpackagetemplateid, account_Id));

                    var pckdatagb = Math.Round((item.pckdatabyte * adjustedValue) / 1024d / 1024d / 1024d, 2);

                    if (pckdatagb >= 10)
                    {
                        packageItems.Add(new
                        {
                            item.packageTemplate,
                            pckdatabyte = item.pckdatabyte * adjustedValue,
                            useddatabyte = item.useddatabyte * adjustedValue,
                            item.active,
                            item.tsexpirationutc,
                            pckdatagb,
                            useddatagb = Math.Round((item.useddatabyte * adjustedValue) / 1024d / 1024d / 1024d, 2),
                            usedpercentage = Math.Round((double)item.useddatabyte / item.pckdatabyte * 100, 2),
                            validity = await packageRepository.GetValidity(item.packageTemplate.prepaidpackagetemplateid)
                        });
                    }


                }

                return Ok(packageItems);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("getSubscriberPackages")]
        public async Task<IActionResult> GetSubscriberPackages(string email)
        {
            try
            {
                Subscriber? subscriber = null;
                var accountIds = await _esimService.GetAccountsByResellerAsync(834);

                if (accountIds.Count != 0)
                {
                    foreach(var account in accountIds)
                    {
                        subscriber = await _esimService.GetSubscriberByEmailAsync(email, account) ?? null;

                        if (subscriber != null) break;

                    }
                }

                List<PackageItem> subscriberPackages = new();

                PackageRepository packageRepository = new PackageRepository();

                foreach (var item in subscriber.imsiList)
                {
                    var packages = await _esimService.CheckBalanceByImsiAsync(item.imsi);

                    if (packages != null && packages.Count > 0)
                    {
                        foreach (var pkg in packages)
                        {
                            subscriberPackages.Add(new PackageItem
                            {
                                packageTemplate = pkg.packageTemplate,
                                pckdatabyte= pkg.pckdatabyte,
                                useddatabyte = pkg.useddatabyte,
                                active = pkg.active,
                                tsexpirationutc = pkg.tsexpirationutc,
                                imsi = item.imsi,

                                pckdatagb = Math.Round(pkg.pckdatabyte / 1024d / 1024d / 1024d, 2),
                                useddatagb = Math.Round(pkg.useddatabyte / 1024d / 1024d / 1024d, 2),
                                usedpercentage = Math.Round((double)pkg.useddatabyte / pkg.pckdatabyte * 100, 2),
                                shopifyEsimUrl = await packageRepository.GetProductLinkByPackageId(pkg.packageTemplate.prepaidpackagetemplateid)
                            });
                        }
                    }
                    else
                    {
                        throw new Exception("No valid packages found!");
                    }
                }

                return Ok(subscriberPackages);
            }
            catch(Exception ex)
            {
                return StatusCode(500,ex.Message);
            }
        }

        [HttpGet("syncWithDb")]
        public async Task<IActionResult> SyncPackages()
        {
            await _shopifyService.SyncShopifyProductsWithDB();
            return Ok();
        }
    }
}
