using System;

namespace SocialBackEnd.Common.DTOs;

public record Paganation
{
    public int Page { set; get; }
    public int Limit { set; get; }

    // One request must not be able to load a whole table.
    private const int MaxLimit = 100;

    /// <summary>Rows to skip and take, with missing or excessive values corrected.</summary>
    public (int Skip, int Take) ToRange()
    {
        var take = Limit <= 0 ? 10 : Math.Min(Limit, MaxLimit);
        return ((Math.Clamp(Page, 1, int.MaxValue / MaxLimit) - 1) * take, take);
    }

}
