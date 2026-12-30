using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs.Customers;
using YMo_BE.Services.Customers;
namespace YMo_BE.Controllers.Customers;
// Public lookup for Guest/Customer; off by default and globally budgeted before provider calls.
[ApiController, Route("api/customer/places"), AllowAnonymous, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), RequestSizeLimit(4096)]
public sealed class CustomerPlacesController(CustomerPlacesService places) : ControllerBase
{
    [HttpPost("autocomplete")]
    public Task<PlaceSuggestionsResponse> Search(PlaceSearchInput input, CancellationToken ct) => places.SearchAsync(input, ct);
    [HttpPost("details")]
    public Task<PlaceLocation> Details(PlaceDetailsInput input, CancellationToken ct) => places.DetailsAsync(input, ct);
    [HttpPost("reverse")]
    public Task<PlaceReverseResponse> Reverse(PlaceReverseInput input, CancellationToken ct) => places.ReverseAsync(input, ct);
}
