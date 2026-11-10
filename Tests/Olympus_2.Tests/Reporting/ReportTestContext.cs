using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>Builds in-memory report contexts and blocks for test report tests; no database.</summary>
public static class ReportTestContext
{
    /// <summary>A context with a site, a unit, and a test session holding a Pass, a Fail and a Recorded reading.</summary>
    public static ReportContext Sample()
    {
        var session = new TestSession
        {
            Id = 1,
            UnitId = 1,
            UnitType = "X-Ray (Fixed)",
            TestType = "Annual survey",
            Physicist = "Pat Physicist",
            TestDate = new DateTime(2026, 3, 2),
            ProtocolName = "Sample protocol",
            ProtocolVersion = 1,
            Results =
            {
                new TestResult
                {
                    Id = 1, SessionId = 1, TestId = "kvp", TestName = "kVp accuracy", Section = "Tube",
                    ResultValue = 80.5, ResultUnit = "kV", Decimals = 1, Status = TestStatus.Pass,
                    LimitMin = 76, LimitMax = 84, SortOrder = 1,
                    Inputs = { ["set"] = "80", ["measured"] = "80.5" }
                },
                new TestResult
                {
                    Id = 2, SessionId = 1, TestId = "output", TestName = "Output repeatability", Section = "Tube",
                    ResultValue = 7.2, ResultUnit = "%", Decimals = 1, Status = TestStatus.Fail,
                    LimitMax = 5, SortOrder = 2,
                    Inputs = { ["r1"] = "10.0", ["r2"] = "10.7" }
                },
                new TestResult
                {
                    Id = 3, SessionId = 1, TestId = "hvl", TestName = "Half-value layer", Section = "Beam",
                    ResultValue = 3.1, ResultUnit = "mm Al", Decimals = 1, Status = TestStatus.Recorded, SortOrder = 3,
                    Inputs = { ["thickness"] = "3.1" }
                }
            }
        };

        return new ReportContext
        {
            Site = new Sites { SiteID = 1, Name = "Riverside Imaging", FacilityName = "Riverside Medical Center", City = "Springfield", State = "IL", ZIP = "62701" },
            Unit = new Units { id = 1, SiteID = 1, Modality = "X-Ray (Fixed)", Make = "Acme", Model = "RX-100", Room = "Room 2", SerialNumber = "SN-1234", LocalID = "XR-01" },
            Session = session,
            Now = new DateTime(2026, 3, 3, 9, 30, 0)
        };
    }

    /// <summary>A block of the given type with its properties parsed from JSON (null for none).</summary>
    public static ReportBlock Block(string type, string? propsJson = null, string id = "b1")
    {
        var props = string.IsNullOrWhiteSpace(propsJson) ? new JsonObject() : JsonNode.Parse(propsJson)!.AsObject();
        return new ReportBlock { Type = type, Id = id, Props = props };
    }
}
