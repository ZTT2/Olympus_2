using System.Collections.Generic;
using Olympus_2.Data;

namespace Olympus_2.Models.Shielding;

/// <summary>The Shielding page's cross-site reads of verifications (SHD-01 designs list, SHD-08 verifications view).</summary>
public static partial class ShieldingVerificationManager
{
    /// <summary>Every verification (without barriers and points), newest survey first.</summary>
    public static List<ShieldingVerification> GetAll() =>
        Db.Query($"SELECT {Columns} FROM ShieldingVerifications ORDER BY Date DESC, ID DESC", Read);
}
