# NCRB Reference Data & Analytics Separation

## Overview
`App_Data/NcrbData/ncrb_reference_data.json` holds official reference statistics published by the **National Crime Records Bureau (NCRB)** (*Crime in India* reports, available at `https://ncrb.gov.in` and `https://data.gov.in`).

No crime statistics are fabricated or pre-seeded by AI. Until an administrator imports verified figures from an official NCRB publication, the dataset arrays remain empty (`isOfficialDataLoaded: false`, `verificationStatus: "Awaiting Official NCRB Data Import"`).

---

## Importing Official NCRB Data
To populate the dashboard with verified NCRB data:
1. Download the official *Crime in India* tables (State/UT-wise, Crime-head-wise, and Year-wise) from `ncrb.gov.in` or `data.gov.in`.
2. Update `metadata` in `ncrb_reference_data.json`:
   - `publicationYear`: e.g., `2022` or `2023`
   - `sourceUrl`: exact dataset/report URL
   - `verificationStatus`: `"Verified Official NCRB Dataset"`
   - `isOfficialDataLoaded`: `true`
3. Populate the three arrays using the schema bound by `NcrbAnalyticsViewModel`:
   - `stateWiseStats`: `{ "stateName": "...", "year": 2022, "category": "...", "totalCases": 0, "crimeRatePerLakh": 0.0 }`
   - `categoryWiseStats`: `{ "categoryName": "...", "year": 2022, "totalCases": 0, "percentageShare": 0.0 }`
   - `yearWiseTrends`: `{ "year": 2022, "totalIpcCases": 0, "totalCyberCrimeCases": 0, "totalReportedCases": 0 }`

---

## Source Attribution Requirements
Whenever official NCRB data is displayed on the Admin Dashboard, the UI must display:
- **Source:** National Crime Records Bureau (NCRB), Ministry of Home Affairs, Government of India
- **Publication & Year:** *Crime in India* (exact year from `metadata.publicationYear`)
- **License:** Government Open Data License – India (GODL)

---

## Separation from CrimeTrackAI Prototype Data
- **Official NCRB Reference Data** (`NcrbReferenceDataset`) is loaded exclusively from `App_Data/NcrbData/ncrb_reference_data.json`.
- **CrimeTrackAI Platform Analytics** (`PlatformCrimeAnalytics`) is computed dynamically from the application's LocalDB (`CrimeReports`, `CyberFraudReports`, `Citizens`, `PoliceOfficers`).
- These two datasets are stored in separate ViewModel properties, rendered in separate dashboard sections/charts, and LocalDB complaints are **never** labeled or merged as official NCRB statistics.
