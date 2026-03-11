using Microsoft.AspNetCore.Mvc;
using teltripAPI.Models.POS.Requests;
using teltripAPI.Repository.POS;

namespace teltripAPI.Controllers.POS
{
    [ApiController]
    [Route("api/pos/[controller]")]
    public class PackageController : ControllerBase
    {
        private POSPackageRepository repository;

        public PackageController(POSPackageRepository repository)
        {
            this.repository = repository;
        }

        [HttpGet("syncAllPackages")]
        public async Task<IActionResult> SyncAllPackages()
        {
            try
            {
                await repository.SyncPackagesWithDatabase();
                return Ok(new { message = "Packages synchronized successfully." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "An error occurred while synchronizing packages.", error = ex.Message });
            }
        }

        [HttpPost("assignPackagesToReseller")]
        public async Task<IActionResult> SyncPackagesWithDatabase([FromBody] AssignPackagesToReseller request)
        {
            await repository.AssignPackagesToReseller(request.Packages, request.ResellerId);

            return Ok();
        }

        [HttpGet("getAllPackages")]
        public async Task<IActionResult> GetAllPackages()
        {
            var packages = await repository.GetAllPackages();
            return Ok(packages);
        }
        [HttpGet("admin/getAllPackagesByResellerId")]
        public async Task<IActionResult> GetAllPackagesByResellerId([FromQuery]int resellerId)
        {
            var packages = await repository.GetPackagesByResellerId(resellerId);
            return Ok(packages);
        }

        [HttpGet("getAllPackagesByResellerId")]
        public async Task<IActionResult> GetAllPackagesByResellerId()
        {
            var resellerIdClaim = User.FindFirst("resellerId")?.Value;

            if (string.IsNullOrEmpty(resellerIdClaim))
            {
                return Unauthorized("ResellerId not found in token");
            }

            if (!int.TryParse(resellerIdClaim, out var resellerId))
            {
                return BadRequest("Invalid ResellerId in token");
            }

            var packages = await repository.GetPackagesByResellerId(resellerId);
            return Ok(packages);
        }
    }
}
