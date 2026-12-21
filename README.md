# TibetNX

**CAM operation and tool review for Siemens NX 2512** · C# / NX Open · v0.22 pilot · MIT

TibetNX brings a work part's CAM operations into one view. A programmer can filter a set of operations, inspect the tools they reference, and compare feed units and stock allowances before opening individual builders in NX. The journal creates a local HTML report and attempts to open a Turkish/English Windows Forms dashboard.

> Use a disposable copy of a test part. The HTML report is read-only. The NX dashboard includes an experimental batch edit that can change operations in the active session. This release has not been validated in NX for production use.

## First run

1. Use a licensed Windows installation with NX CAM and C# journaling support. The source targets NX 2512.8500 and .NET 8. Siemens libraries are not included.
2. Download [the journal](TibetNX_2512_v022_ManufacturingStudio.cs) and open a test work part with a CAM setup in Manufacturing.
3. Find **Journal Play** in NX and select the downloaded C# file. If journaling is restricted, check with your NX administrator.
4. Check the operation count and report path in the Listing Window. Open the timestamped HTML file under `%TEMP%\TibetNX` in a browser. The report remains available if the optional dashboard fails.
5. Compare a known operation with its NX dialog. Check tool number, spindle speed, feed mode, feed value and inheritance. A blank may mean missing or unsupported data. Never interpret it as zero.

## Reviewing a process

| Question | Where to look | Limit |
| --- | --- | --- |
| Which operations share a tool? | Tool summary and operation filters | Tool numbers can repeat across distinct NX objects. |
| Which operations dominate reported time? | Time Pareto | Raw NX times do not establish actual cycle time. |
| What would a feed change look like? | HTML feed preview | Only eligible operations are shown. The preview does not write to NX. |
| What has changed since the last review? | Dashboard revision snapshots | A snapshot captures a point in time. Rerun after edits. |

### Example with synthetic data

For a 10 mm cutter at 3,000 rpm with four cutting edges and a feed of 1,200 mm/min, the nominal values are 94.25 m/min and 0.10 mm/tooth. The calculator assumes nominal diameter. It does not compensate for engagement or chip thinning.

For pure rotation at a fixed diameter, angular speed in degrees per minute is `360 × tangential feed / (π × diameter)`. At 2,000 mm and 500 mm/min the result is 28.65°/min. This is a geometric conversion only. Controller modes, coordinated axes and postprocessor behavior determine how motion is programmed.

## Verification

Run `node --test test.mjs` with Node.js 20+ from the repository root. The tests extract the actual JavaScript helpers embedded in the report and exercise nominal milling values, fixed-diameter rotation and feed preview guards. They do not compile C# or exercise NX Open.

For a manual smoke test, compare the report against a small synthetic setup containing two operations sharing a tool. Check that the HTML preview excludes an inherited feed. Close the dashboard without editing and confirm the part remains unchanged. Validate any edited toolpaths independently in NX before use.

## Türkçe hızlı başlangıç

NX Manufacturing içinde bir test parçasının kopyasını açın. **Journal Play** ile C# dosyasını çalıştırın. Listing Window içinde gösterilen yerel HTML raporunu açıp operasyon sayısını, takım bilgilerini ve ilerleme birimlerini NX ile karşılaştırın. HTML önizlemesi parçaya yazmaz. NX panelindeki deneysel toplu düzenleme aktif operasyonları değiştirebilir.

## Contributing

Include the NX build, part units, operation type, expected result and observed result in an issue. Use synthetic examples. Keep production parts, tool libraries, reports, snapshots, NC files and customer information private. Review local exports before sharing because they can contain manufacturing data.

[MIT license](LICENSE) covers the repository code. Siemens NX is a separate product. This independent project is not affiliated with Siemens.
