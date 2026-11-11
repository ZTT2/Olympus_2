using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.Tests.Suites;
internal static class PageFixtures
{
    internal const string D2Example = """
{
  "format": "olympus-test-suite",
  "schemaVersion": 4,
  "suite": {
    "modality": "CT",
    "name": "Pages"
  },
  "definition": {
    "pages": [
      {
        "id": "kvpRun",
        "name": "Tube potential by technique",
        "test": "kvpAccuracy",
        "tables": [
          {
            "id": "exposures",
            "label": "Exposures",
            "rowLabel": "Technique",
            "rows": {
              "mode": "fixed",
              "labels": [
                "60 kVp",
                "80 kVp",
                "100 kVp",
                "120 kVp"
              ]
            },
            "statColumns": [
              "kv1",
              "kv2",
              "kv3"
            ],
            "import": {
              "columns": {
                "kv1": [
                  "Meas 1"
                ],
                "kv2": [
                  "Meas 2"
                ],
                "kv3": [
                  "Meas 3"
                ]
              },
              "rowHeader": "Technique",
              "skipRows": 0,
              "decimal": "auto"
            },
            "columns": [
              {
                "id": "set",
                "label": "Set",
                "unit": "kV",
                "kind": "reading",
                "defaults": [
                  60,
                  80,
                  100,
                  120
                ]
              },
              {
                "id": "kv1",
                "label": "Exposure 1",
                "unit": "kV",
                "kind": "reading"
              },
              {
                "id": "kv2",
                "label": "Exposure 2",
                "unit": "kV",
                "kind": "reading"
              },
              {
                "id": "kv3",
                "label": "Exposure 3",
                "unit": "kV",
                "kind": "reading"
              },
              {
                "id": "filter",
                "label": "Filter",
                "kind": "choice",
                "items": [
                  "None",
                  "Al 1 mm",
                  "Cu 0.1 mm"
                ],
                "defaults": [
                  "None",
                  "None",
                  "None",
                  "None"
                ]
              },
              {
                "id": "note",
                "label": "Note",
                "kind": "text"
              },
              {
                "id": "err",
                "label": "Error",
                "unit": "%",
                "kind": "calculated",
                "formula": "({row.mean} - {set}) / {set} times 100",
                "decimals": 1
              },
              {
                "id": "cv",
                "label": "CV",
                "unit": "%",
                "kind": "calculated",
                "formula": "{row.cov} times 100",
                "decimals": 2
              },
              {
                "id": "abserr",
                "label": "Absolute error",
                "unit": "%",
                "kind": "calculated",
                "formula": "abs({err})",
                "decimals": 1
              }
            ]
          }
        ],
        "cells": [
          {
            "id": "temp",
            "label": "Room temperature",
            "unit": "°C",
            "kind": "reading"
          }
        ]
      }
    ],
    "tests": [
      {
        "id": "kvpAccuracy",
        "name": "kVp accuracy",
        "section": "X-ray output",
        "inputs": [],
        "formula": "max({data.kvpRun.exposures.abserr})",
        "resultUnit": "%",
        "decimals": 1,
        "limits": {
          "max": "5"
        }
      }
    ],
    "overrides": [
      {
        "make": "Acme",
        "ops": [
          {
            "op": "patchPage",
            "id": "kvpRun",
            "set": {
              "tables": {
                "exposures": {
                  "rows": {
                    "labels": [
                      "70 kVp",
                      "90 kVp",
                      "110 kVp"
                    ]
                  },
                  "columns": {
                    "set": {
                      "defaults": [
                        70,
                        90,
                        110
                      ]
                    },
                    "filter": {
                      "defaults": [
                        "None",
                        "None",
                        "None"
                      ]
                    }
                  }
                }
              }
            }
          }
        ]
      },
      {
        "make": "Beta",
        "ops": [
          {
            "op": "addPage",
            "page": {
              "id": "extra",
              "name": "Extra readings",
              "cells": [
                {
                  "id": "ref1",
                  "label": "Reference reading",
                  "unit": "mGy"
                }
              ]
            }
          }
        ]
      }
    ]
  }
}
""";
    internal static SuiteDefinition Definition() => SuiteJson.Read(D2Example).Definition!;
}
