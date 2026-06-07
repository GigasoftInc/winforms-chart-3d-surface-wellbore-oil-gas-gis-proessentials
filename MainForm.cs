using System;
using System.IO;
using System.Windows.Forms;
using Gigasoft.ProEssentials;
using Gigasoft.ProEssentials.Enums;
using System.Drawing;
using System.Globalization;

namespace WellBoreChart
{
    /// <summary>
    /// ProEssentials WinForms 3D Wellbore Flythrough — Pe3do Example 403
    ///
    /// Demonstrates a complete 3D subsurface visualization with animated
    /// camera flythrough using Pe3do, the ProEssentials Direct3D chart object.
    ///
    /// Features:
    ///   - 200x200 terrain surface from real binary elevation data (terrain2.bin)
    ///   - Custom polygon colors: concentric target rings on the surface
    ///   - Well bore trajectories loaded from DirData1.txt as 3D tube annotations
    ///   - Roller-coaster style animated flythrough down each well bore
    ///   - Keys 0-9: press to fly down a well — press again to toggle back
    ///   - 25ms timer advances camera along the well path with simultaneous rotation
    ///   - SetViewingAt() moves the camera to each annotation point per tick
    ///   - Contour color legend (BlueCyanGreenYellowBrownWhite)
    ///   - Custom right-click menu: "Zoom Rotate on Center" toggle
    ///   - Hover tooltip: surface Y value or well XYZ coordinates
    ///   - SurfaceNullDataGaps with NullDataValue=80 creates a borehole void
    ///   - Polygon and ellipse annotations mark the drill target zone
    ///   - Direct3D render engine for maximum 3D performance
    ///
    /// Data files required (copied to output directory automatically on build):
    ///   terrain2.bin  — 2,250,000 Int32 elevation values (1500x1500 grid)
    ///   DirData1.txt  — tab-delimited wellbore trajectory coordinates
    ///                   "Y" in column 0 marks start of a new well path
    ///
    /// Controls:
    ///   Keys 0-9      — fly down well 0-9, press same key again to exit
    ///   Left drag     — rotate the 3D scene
    ///   Shift + drag  — translate/pan the scene
    ///   Middle drag   — rotate the light source
    ///   Mouse wheel   — zoom in/out
    ///   Double-click  — start/stop auto-rotation
    ///   Right-click   — context menu
    /// </summary>
    public partial class MainForm : Form
    {
        // The ProEssentials Direct3D chart control. Built in code (no designer).
        private Pe3do Pe3do1;

        // -----------------------------------------------------------------------
        // Animation state
        //
        // m_nCurrentAnnotation: which well (0-9) is currently being flown down.
        //   -1 means no animation is active.
        //
        // m_nAnimationViewIndex: how many steps we have advanced along the current
        //   well's annotation path since the flythrough started.
        //
        // m_nAnnotationStartIndices[]: the annotation array index where each
        //   well's path begins. Used to jump the camera to the start of a well
        //   and to know when we've reached the end of the path.
        // -----------------------------------------------------------------------
        private int m_nCurrentAnnotation  = -1;
        private int m_nAnimationViewIndex = 0;
        private int[] m_nAnnotationStartIndices = new int[25];

        // System.Windows.Forms.Timer drives the animation — 25ms interval gives
        // ~40fps flythrough. (WPF used a DispatcherTimer at DispatcherPriority.Input;
        // the WinForms UI-thread timer is the direct equivalent here.)
        private System.Windows.Forms.Timer Timer1 = new System.Windows.Forms.Timer();

        public MainForm()
        {
            // ---- host shell (built in code; no XAML, no designer) ----
            this.Text = "ProEssentials — 3D Wellbore Flythrough";
            this.ClientSize = new Size(1250, 1050);
            this.MinimumSize = new Size(900, 600);

            Pe3do1 = new Pe3do();
            Pe3do1.Dock = DockStyle.Fill;
            this.Controls.Add(Pe3do1);

            this.FormClosing += new FormClosingEventHandler(MainForm_FormClosing);
            this.Load += new EventHandler(MainForm_Load);

            // Wire up all events before the form's Load event fires.

            // MouseMove: reads hot spot under cursor and updates the window title
            // with surface value or well coordinate data
            Pe3do1.MouseMove += new MouseEventHandler(Pe3do1_MouseMove);

            // KeyDown: keys 0-9 start/stop the animated flythrough down a well bore
            Pe3do1.KeyDown += new KeyEventHandler(Pe3do1_KeyDown);

            // PeCustomTrackingDataText: fires when tooltip needs surface data text
            Pe3do1.PeCustomTrackingDataText += new Pe3do.CustomTrackingDataTextEventHandler(Pe3do1_PeCustomTrackingDataText);

            // PeCustomTrackingOtherText: fires when tooltip needs well annotation text.
            // "Other" fires for non-data hot spots such as graph annotations (well tubes).
            Pe3do1.PeCustomTrackingOtherText += new Pe3do.CustomTrackingOtherTextEventHandler(Pe3do1_PeCustomTrackingOtherText);

            // PeCustomMenu: fires when user clicks the custom right-click menu item
            // "Zoom Rotate on Center" to toggle between ViewingMode.Center and DataLocation
            Pe3do1.PeCustomMenu += new Pe3do.CustomMenuEventHandler(Pe3do1_PeCustomMenu);

            // Timer1 drives the animation — each tick advances the camera one step
            Timer1.Tick += new EventHandler(Timer1_Tick);
            Timer1.Interval = 25; // 25ms = ~40fps
        }

        // -----------------------------------------------------------------------
        // MainForm_Load — chart initialization
        //
        // Always initialize ProEssentials after the control's window handle
        // exists. In WinForms the Form.Load event is the correct place — the
        // native PE control is created and ready by then.
        // -----------------------------------------------------------------------
        void MainForm_Load(object sender, EventArgs e)
        {
            // Freeze suspends rendering during initialization — prevents partial
            // renders flickering on screen while properties are being set.
            // Always unfreeze at the end of init.
            Pe3do1.Freeze = true;

            // =======================================================================
            // Step 1 — Load terrain surface data from terrain2.bin
            //
            // terrain2.bin contains a 1500x1500 grid of Int32 elevation values.
            // We extract a random 200x200 region to get a varied landscape each run.
            // FastCopyFrom() bulk-transfers float arrays to the chart — far faster
            // than the PeData.Y[s,p] indexer for large datasets.
            // =======================================================================
            int Row, Col, o, nQ;
            int nStartRow, nStartCol, nEndRow, nEndCol;
            int nTargetRows, nTargetCols;
            int rowcounter, colcounter;
            bool foundtargetindex = false;

            Random Rand_Num = new Random(unchecked((int)DateTime.Now.Ticks));
            int nRndRow = (int)(Rand_Num.NextDouble() * 300.0F);
            int nRndCol = (int)(Rand_Num.NextDouble() * 300.0F);

            nStartRow   = nRndRow;
            nEndRow     = nRndRow + 200;
            nTargetRows = nEndRow - nStartRow + 1;
            nStartCol   = nRndCol;
            nEndCol     = nRndCol + 200;
            nTargetCols = nEndCol - nStartCol + 1;
            nQ = nTargetRows * nTargetCols;

            Int32[] pElevData = new Int32[2250000];

            string filepath = Path.Combine(AppContext.BaseDirectory, "terrain2.bin");
            FileStream fs = null;
            try
            {
                fs = new FileStream(filepath, FileMode.Open);
            }
            catch
            {
                MessageBox.Show(
                    "terrain2.bin not found.\n\nMake sure terrain2.bin is in the same folder as the executable.",
                    "File Not Found", MessageBoxButtons.OK);
                Application.Exit();
                return;
            }

            BinaryReader r = new BinaryReader(fs);
            for (o = 0; o < 2250000; o++)
                pElevData[o] = r.ReadInt32();
            fs.Close();

            float[] pMyXData = new float[nQ];
            float[] pMyYData = new float[nQ];
            float[] pMyZData = new float[nQ];
            rowcounter = 0;
            colcounter = 0;

            for (Row = 0; Row < 1500; Row++)
            {
                for (Col = 0; Col < 1500; Col++)
                {
                    foundtargetindex = false;
                    if (Row >= nStartRow && Row <= nEndRow)
                    {
                        if (Col >= nStartCol && Col <= nEndCol)
                        {
                            foundtargetindex = true;
                            o = (rowcounter * nTargetRows) + colcounter;
                            pMyXData[o] = Col + 1;
                            pMyZData[o] = Row + 1;
                            pMyYData[o] = (float)(pElevData[(Row * 1500) + Col] * 0.1);
                        }
                    }
                    if (foundtargetindex)
                        colcounter = colcounter + 1;
                }
                if (foundtargetindex)
                    rowcounter = rowcounter + 1;
            }

            Pe3do1.PeData.Subsets = nTargetRows;
            Pe3do1.PeData.Points  = nTargetCols;

            // FastCopyFrom bulk-transfers float arrays — much faster than indexer for 40,000+ points
            Pe3do1.PeData.X.FastCopyFrom(pMyXData, nQ);
            Pe3do1.PeData.Y.FastCopyFrom(pMyYData, nQ);
            Pe3do1.PeData.Z.FastCopyFrom(pMyZData, nQ);

            // =======================================================================
            // Step 2 — Base surface rendering properties
            // =======================================================================

            // Zoom limits control mouse wheel range
            Pe3do1.PePlot.Option.DxZoomMax = 5F;
            Pe3do1.PePlot.Option.DxZoomMin = -4F;

            // Viewport pan and wheel sensitivity tuning
            Pe3do1.PePlot.Option.DxViewportPanFactor            = 2.0F;
            Pe3do1.PeUserInterface.Scrollbar.MouseWheelZoomFactor = 3.75F;

            // Reinitialize to lock in data before reading back ManualMax/Min
            // values which are needed to center the well annotations on the surface
            Pe3do1.PeFunction.Reinitialize();

            // Read back the auto-calculated data extents so we can center well paths
            float centerx = (float)(Pe3do1.PeGrid.Configure.ManualMaxX + Pe3do1.PeGrid.Configure.ManualMinX) / 2.0F;
            float centerz = (float)(Pe3do1.PeGrid.Configure.ManualMaxZ + Pe3do1.PeGrid.Configure.ManualMinZ) / 2.0F;
            float starty  = Pe3do1.PeData.Y[99, 99]; // Y value at center of surface for vertical anchoring

            // ThreeDGraphPlottingMethod.Two = shaded surface with optional wireframe overlay
            Pe3do1.PePlot.Method               = ThreeDGraphPlottingMethod.Two;
            Pe3do1.PePlot.Option.ShowWireFrame = true;

            // =======================================================================
            // Step 3 — Custom polygon colors (target rings)
            //
            // PointColors[s,p] overrides the contour color at each grid point.
            // We paint concentric rings around the center of the surface to
            // create a drill target / bullseye graphic visible from above.
            // The innermost ring uses NullDataValue=80 to create a void (borehole).
            // =======================================================================

            // Base color for entire surface — olive/yellow-green
            for (int s = 0; s <= 199; s++)
                for (int p = 0; p <= 199; p++)
                    Pe3do1.PeColor.PointColors[s, p] = Color.FromArgb(102, 178, 178, 0);

            int nx, ny;

            // Ring 1-10: void (borehole) — NullDataValue removes the surface polygons
            Color cNull = Color.FromArgb(0, 0, 0, 0);
            for (int s = 1; s <= 10; s++)
                for (int p = 0; p <= 359; p++)
                {
                    nx = (int)(100 + Math.Cos((double)p) * s);
                    ny = (int)(100 + Math.Sin((double)p) * s);
                    Pe3do1.PePlot.PointColors[nx, ny] = cNull;
                    Pe3do1.PeData.Y[nx, ny] = 80.0F; // set to NullDataValue
                }

            // Ring 11-20: light grey
            Color cGrey = Color.FromArgb(255, 198, 198, 198);
            for (int s = 11; s <= 20; s++)
                for (int p = 0; p <= 359; p++)
                {
                    nx = (int)(100 + Math.Cos((double)p) * s);
                    ny = (int)(100 + Math.Sin((double)p) * s);
                    Pe3do1.PePlot.PointColors[nx, ny] = cGrey;
                }

            // Ring 21-30: dark red
            Color cRed = Color.FromArgb(255, 178, 0, 0);
            for (int s = 21; s <= 30; s++)
                for (int p = 0; p <= 359; p++)
                {
                    nx = (int)(100 + Math.Cos((double)p) * s);
                    ny = (int)(100 + Math.Sin((double)p) * s);
                    Pe3do1.PePlot.PointColors[nx, ny] = cRed;
                }

            // Ring 31-50: medium grey (outer ring)
            Color cMidGrey = Color.FromArgb(255, 148, 148, 148);
            for (int s = 31; s <= 50; s++)
                for (int p = 0; p <= 359; p++)
                {
                    nx = (int)(100 + Math.Cos((double)p) * s);
                    ny = (int)(100 + Math.Sin((double)p) * s);
                    Pe3do1.PePlot.PointColors[nx, ny] = cMidGrey;
                }

            // =======================================================================
            // Step 4 — Contour color scale
            // ContourColorBlends must be set BEFORE ContourColorSet — always.
            // =======================================================================
            Pe3do1.PeColor.ContourColorBlends = 40;
            Pe3do1.PeColor.ContourColorSet    = ContourColorSet.BlueCyanGreenYellowBrownWhite;
            Pe3do1.PePlot.Option.ShowContour  = ShowContour.BottomLines;
            Pe3do1.PeLegend.ContourLegendPrecision = ContourLegendPrecision.TwoDecimals;

            // =======================================================================
            // Step 5 — Camera / view defaults
            // =======================================================================
            Pe3do1.PeUserInterface.Scrollbar.ViewingHeight = 35;  // elevation angle
            Pe3do1.PePlot.DegreeOfRotation                 = 135; // initial horizontal rotation

            Pe3do1.PeUserInterface.Scrollbar.ScrollSmoothness        = 3;
            Pe3do1.PeUserInterface.Scrollbar.MouseWheelZoomSmoothness = 3;
            Pe3do1.PeUserInterface.Scrollbar.PinchZoomSmoothness      = 2;

            // SurfaceNullDataGaps = true renders gaps where data equals NullDataValue
            // This creates the visible borehole void in the surface
            Pe3do1.PeData.SurfaceNullDataGaps = true;
            Pe3do1.PeData.NullDataValue       = 80;

            Pe3do1.PeUserInterface.HotSpot.Data = true;

            // Manual Y scale — fixes the vertical extent regardless of random terrain
            Pe3do1.PeGrid.Configure.ManualScaleControlY = ManualScaleControl.MinMax;
            Pe3do1.PeGrid.Configure.ManualMinY          = 0;
            Pe3do1.PeGrid.Configure.ManualMaxY          = 1700;

            Pe3do1.PePlot.Allow.WireFrame         = false;
            Pe3do1.PePlot.Allow.SurfaceContour    = true;
            Pe3do1.PeUserInterface.Dialog.Style   = false;
            Pe3do1.PeLegend.Show                  = true;
            Pe3do1.PeUserInterface.Menu.LegendLocation = MenuControl.Show;
            Pe3do1.PeColor.BarBorderColor         = Color.FromArgb(200, 80, 80, 80);

            // Tooltip — shows Y value on surface hover, XYZ on well tube hover
            Pe3do1.PeUserInterface.Cursor.PromptTracking         = true;
            Pe3do1.PeUserInterface.Cursor.PromptStyle            = CursorPromptStyle.ZValue;
            Pe3do1.PeData.Precision                              = DataPrecision.TwoDecimals;
            Pe3do1.PeUserInterface.Cursor.HighlightColor         = Color.FromArgb(255, 255, 0, 0);
            Pe3do1.PeUserInterface.Cursor.TrackingCustomDataText = true;
            Pe3do1.PeUserInterface.Cursor.PromptLocation         = CursorPromptLocation.ToolTip;
            Pe3do1.PeUserInterface.Cursor.TrackingCustomOtherText = true;

            Pe3do1.PeUserInterface.Cursor.TrackingTooltipBkColor   = Color.FromArgb(0, 80, 80, 80);
            Pe3do1.PeUserInterface.Cursor.TrackingTooltipTextColor = Color.FromArgb(0, 245, 245, 245);
            Pe3do1.PeUserInterface.Cursor.TrackingTooltipMaxWidth  = 200;

            // Export defaults
            Pe3do1.PeSpecial.DpiX = 600;
            Pe3do1.PeSpecial.DpiY = 600;
            Pe3do1.PeUserInterface.Dialog.ExportSizeDef   = ExportSizeDef.NoSizeOrPixel;
            Pe3do1.PeUserInterface.Dialog.ExportTypeDef   = ExportTypeDef.Png;
            Pe3do1.PeUserInterface.Dialog.ExportDestDef   = ExportDestDef.Clipboard;
            Pe3do1.PeUserInterface.Dialog.ExportUnitXDef  = "1280";
            Pe3do1.PeUserInterface.Dialog.ExportUnitYDef  = "768";
            Pe3do1.PeUserInterface.Dialog.ExportImageDpi  = 300;
            Pe3do1.PeUserInterface.Dialog.AllowEmfExport  = false;
            Pe3do1.PeUserInterface.Dialog.AllowWmfExport  = false;
            Pe3do1.PeUserInterface.Dialog.AllowSvgExport  = false;

            Pe3do1.PeUserInterface.Menu.DataShadow = MenuControl.Show;

            // =======================================================================
            // Step 6 — Load wellbore trajectories from DirData1.txt
            //
            // Each well path is a series of 3D points stored as tab-delimited lines.
            // A line with "Y" in column 0 marks the start of a new well.
            // Points are stored as ProEssentials Graph Annotations using:
            //   MediumSolidLine — first point of each well path (starts a new line)
            //   LineContinue    — subsequent points (continues the line)
            //   Pointer         — label at the end of each well ("Well 0", "Well 1"...)
            //
            // White color marks formation boundaries at specific depth intervals.
            // m_nAnnotationStartIndices[] records where each well starts in the array
            // so the animation can jump to the correct starting point.
            // =======================================================================

            // DxFitControlShape = false prevents the camera auto-fitting the scene
            // on init — we control the view manually
            Pe3do1.PePlot.Option.DxFitControlShape = false;
            Pe3do1.PePlot.Option.DxZoom            = .2F;

            int nWellCount = 0;
            int aCnt       = 0;
            bool bFindFirst = true;
            string[] fileArray = { "", "" };

            try
            {
                fileArray = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "DirData1.txt"));
            }
            catch
            {
                MessageBox.Show(
                    "DirData1.txt not found.\n\nMake sure DirData1.txt is in the same folder as the executable.",
                    "File Not Found", MessageBoxButtons.OK);
                Application.Exit();
                return;
            }

            for (int i = 0; i < fileArray.Length; i++)
            {
                string line = fileArray[i];
                if (line.Length < 3) continue;

                var columns = line.Split('\t');
                string valueY = columns[0];
                string valueZ = columns[1];
                string valueX = columns[2];

                if (valueY == "Y") // header row — start of a new well
                {
                    bFindFirst = true;

                    // Add a "Well N" label at the end of the previous well path
                    if (nWellCount > 0)
                    {
                        Pe3do1.PeAnnotation.Graph.X[aCnt]    = Pe3do1.PeAnnotation.Graph.X[aCnt - 1];
                        Pe3do1.PeAnnotation.Graph.Z[aCnt]    = Pe3do1.PeAnnotation.Graph.Z[aCnt - 1];
                        Pe3do1.PeAnnotation.Graph.Y[aCnt]    = Pe3do1.PeAnnotation.Graph.Y[aCnt - 1];
                        Pe3do1.PeAnnotation.Graph.Text[aCnt] = "|lWell " + (nWellCount - 1).ToString();
                        Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.Pointer;
                        Pe3do1.PeAnnotation.Graph.Color[aCnt]= Color.FromArgb(255, 255, 255, 255);
                        m_nAnnotationStartIndices[nWellCount] = aCnt; // record end of this well for animation bounds
                        aCnt++;
                    }
                    nWellCount++;
                    continue;
                }

                // Parse and scale the well coordinates to match the terrain grid.
                // /100 and /9 scale factors map survey feet to chart data units.
                float fY = float.Parse(valueY, CultureInfo.InvariantCulture.NumberFormat);
                float fZ = float.Parse(valueZ, CultureInfo.InvariantCulture.NumberFormat);
                float fX = float.Parse(valueX, CultureInfo.InvariantCulture.NumberFormat);

                Pe3do1.PeAnnotation.Graph.X[aCnt] = (-fX / 100) + centerx;
                Pe3do1.PeAnnotation.Graph.Z[aCnt] = (-fZ / 100) + centerz;
                Pe3do1.PeAnnotation.Graph.Y[aCnt] = starty - (fY / 9);

                Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";

                // Default color: green. White marks formation boundaries at depth intervals.
                Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 0, 255, 0);
                float annY = (float)Pe3do1.PeAnnotation.Graph.Y[aCnt];
                if ((annY > 250 && annY < 270) || (annY > 500 && annY < 520) ||
                    (annY > 750 && annY < 770) || (annY > 1000 && annY < 1020) ||
                    (annY > 1250 && annY < 1270))
                    Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 255, 255, 255);

                // First point of a well starts a new line; subsequent points continue it
                if (bFindFirst)
                {
                    Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.MediumSolidLine;
                    bFindFirst = false;
                }
                else
                    Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.LineContinue;

                aCnt++;
            }

            // =======================================================================
            // Step 7 — Polygon annotation marking the drill target at surface level
            //
            // StartPoly / AddPolyPoint / EndPolygon define a closed polygon in 3D space.
            // This draws a cyan rectangle around the target zone at the surface.
            // =======================================================================
            Pe3do1.PeAnnotation.Graph.X[aCnt]    = Pe3do1.PeAnnotation.Graph.X[aCnt - 1] - 2;
            Pe3do1.PeAnnotation.Graph.Z[aCnt]    = Pe3do1.PeAnnotation.Graph.Z[aCnt - 1] + 4;
            Pe3do1.PeAnnotation.Graph.Y[aCnt]    = Pe3do1.PeAnnotation.Graph.Y[aCnt - 1] - 24;
            Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.StartPoly;
            aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt]    = Pe3do1.PeAnnotation.Graph.X[aCnt - 2] - 2;
            Pe3do1.PeAnnotation.Graph.Z[aCnt]    = Pe3do1.PeAnnotation.Graph.Z[aCnt - 2] + 4;
            Pe3do1.PeAnnotation.Graph.Y[aCnt]    = Pe3do1.PeAnnotation.Graph.Y[aCnt - 2] + 24;
            Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AddPolyPoint;
            aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt]    = Pe3do1.PeAnnotation.Graph.X[aCnt - 3] - 2;
            Pe3do1.PeAnnotation.Graph.Z[aCnt]    = Pe3do1.PeAnnotation.Graph.Z[aCnt - 3] - 4;
            Pe3do1.PeAnnotation.Graph.Y[aCnt]    = Pe3do1.PeAnnotation.Graph.Y[aCnt - 3] + 24;
            Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AddPolyPoint;
            aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt]    = Pe3do1.PeAnnotation.Graph.X[aCnt - 4] - 2;
            Pe3do1.PeAnnotation.Graph.Z[aCnt]    = Pe3do1.PeAnnotation.Graph.Z[aCnt - 4] - 4;
            Pe3do1.PeAnnotation.Graph.Y[aCnt]    = Pe3do1.PeAnnotation.Graph.Y[aCnt - 4] - 24;
            Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.EndPolygon;
            Pe3do1.PeAnnotation.Graph.Color[aCnt]= Color.FromArgb(255, 0, 255, 255);
            aCnt++;

            // =======================================================================
            // Step 8 — Ellipse annotations marking the target at depth
            //
            // AxisDirection + MajorMinorRadii + EllipseMedium/EllipseThin define
            // oriented ellipses in 3D space. Each ellipse requires:
            //   1. AxisDirection point (defines orientation vector)
            //   2. MajorMinorRadii point (defines ellipse dimensions)
            //   3. EllipseMedium or EllipseThin center point
            // =======================================================================

            // Ellipse 1 — medium ring at shallow depth
            Pe3do1.PeAnnotation.Graph.X[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Y[aCnt] = 1;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AxisDirection; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 10; Pe3do1.PeAnnotation.Graph.Y[aCnt] = 10;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 1;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.MajorMinorRadii; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = centerx; Pe3do1.PeAnnotation.Graph.Z[aCnt] = centerz;
            Pe3do1.PeAnnotation.Graph.Y[aCnt] = starty - 175; Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt]  = (int)GraphAnnotationType.EllipseMedium;
            Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 255, 0, 0); aCnt++;

            // Ellipses 2, 3, 4 — progressively thinner rings at deeper levels
            Pe3do1.PeAnnotation.Graph.X[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Y[aCnt] = 1;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AxisDirection; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 20; Pe3do1.PeAnnotation.Graph.Y[aCnt] = 20;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 1;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.MajorMinorRadii; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = centerx; Pe3do1.PeAnnotation.Graph.Z[aCnt] = centerz;
            Pe3do1.PeAnnotation.Graph.Y[aCnt] = starty - 500; Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt]  = (int)GraphAnnotationType.EllipseMedium;
            Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 255, 0, 0); aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Y[aCnt] = 1;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AxisDirection; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 15; Pe3do1.PeAnnotation.Graph.Y[aCnt] = 15;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 1;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.MajorMinorRadii; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = centerx; Pe3do1.PeAnnotation.Graph.Z[aCnt] = centerz;
            Pe3do1.PeAnnotation.Graph.Y[aCnt] = starty - 500; Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt]  = (int)GraphAnnotationType.EllipseThin;
            Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 255, 0, 0); aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Y[aCnt] = 1;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AxisDirection; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 10; Pe3do1.PeAnnotation.Graph.Y[aCnt] = 10;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 1;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.MajorMinorRadii; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = centerx; Pe3do1.PeAnnotation.Graph.Z[aCnt] = centerz;
            Pe3do1.PeAnnotation.Graph.Y[aCnt] = starty - 500; Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt]  = (int)GraphAnnotationType.EllipseThin;
            Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 255, 0, 0); aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Y[aCnt] = 1;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 0;  Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.AxisDirection; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = 5; Pe3do1.PeAnnotation.Graph.Y[aCnt] = 5;
            Pe3do1.PeAnnotation.Graph.Z[aCnt] = 1; Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt] = (int)GraphAnnotationType.MajorMinorRadii; aCnt++;

            Pe3do1.PeAnnotation.Graph.X[aCnt] = centerx; Pe3do1.PeAnnotation.Graph.Z[aCnt] = centerz;
            Pe3do1.PeAnnotation.Graph.Y[aCnt] = starty - 500; Pe3do1.PeAnnotation.Graph.Text[aCnt] = "";
            Pe3do1.PeAnnotation.Graph.Type[aCnt]  = (int)GraphAnnotationType.EllipseThin;
            Pe3do1.PeAnnotation.Graph.Color[aCnt] = Color.FromArgb(255, 255, 0, 0); aCnt++;

            // =======================================================================
            // Step 9 — Well tube rendering
            //
            // LinesOrTubes.AllTubes renders all line annotations as 3D tubes
            // instead of simple lines — dramatically improves visual quality
            // for wellbore paths in a 3D scene.
            // TubeThicknessMin / TubeThicknessInc control tube diameter.
            // =======================================================================
            Pe3do1.PePlot.Option.TubeThicknessMin = .5f;
            Pe3do1.PePlot.Option.TubeThicknessInc = 1.0f;
            Pe3do1.PePlot.LinesOrTubes            = LinesOrTubes.AllTubes;

            // =======================================================================
            // Step 10 — Annotation display settings
            // =======================================================================
            Pe3do1.PeAnnotation.InFront                           = false; // annotations render behind surface
            Pe3do1.PeAnnotation.Show                              = true;
            Pe3do1.PeAnnotation.Graph.Show                        = true;
            Pe3do1.PeAnnotation.Graph.LeftJustificationOutside    = true;
            Pe3do1.PeAnnotation.Graph.SymbolObstacles             = true;
            Pe3do1.PeFont.GraphAnnotationTextSize                 = 85;
            Pe3do1.PeAnnotation.Graph.AnnotationTextFixedSize     = true;
            Pe3do1.PeUserInterface.HotSpot.GraphAnnotation        = true;

            Pe3do1.PeUserInterface.Menu.AnnotationControl         = true;
            Pe3do1.PeUserInterface.Menu.ShowAnnotationText        = MenuControl.Show;
            Pe3do1.PeUserInterface.Menu.AnnotationTextFixedSize   = MenuControl.Show;
            Pe3do1.PeUserInterface.Menu.Rotation                  = MenuControl.Hide; // only via double-click

            // =======================================================================
            // Step 11 — Custom right-click menu item
            //
            // CustomMenuText[0] adds one item to the right-click context menu.
            // CustomMenuState[0,0] = Checked shows a checkmark next to the item.
            // The PeCustomMenu event fires when user clicks this item.
            // =======================================================================
            Pe3do1.PeUserInterface.Menu.CustomMenuText[0]         = "Zoom Rotate on Center ";
            Pe3do1.PeUserInterface.Menu.CustomMenuState[0, 0]     = CustomMenuState.Checked;
            Pe3do1.PeUserInterface.Menu.CustomMenuLocation[0]     = CustomMenuLocation.AboveSeparator;

            // =======================================================================
            // Step 12 — Set initial camera position at the first well's start point
            //
            // SetViewingAt() moves the Direct3D camera to look at a specific
            // 3D coordinate. We start at annotation index 0 (first well, first point).
            // =======================================================================
            float x = (float)Pe3do1.PeAnnotation.Graph.X[0];
            float y = (float)Pe3do1.PeAnnotation.Graph.Y[0];
            float z = (float)Pe3do1.PeAnnotation.Graph.Z[0];
            Pe3do1.PeFunction.SetViewingAt(x, y, z);

            // OctTree spatial indexing — dramatically speeds up hot spot testing
            // during mouse interaction when the scene has many annotation points
            Pe3do1.PeUserInterface.HotSpot.DxScatterOctTreeSize = 20000;

            // =======================================================================
            // Step 13 — Subtitles with instructions
            // "| |" in subtitle text creates a line break
            // =======================================================================
            Pe3do1.PeString.MainTitle            = "3D Wellbore Flythrough — ProEssentials WinForms Direct3D";
            Pe3do1.PeString.SubTitle             = "||Mouse Wheel zooms. Mouse Drag rotates. Mouse Drag+SHIFT shifts image. ";
            Pe3do1.PeString.MultiSubTitles[0]    = "||Double Click start/stop Rotation. Mouse Drag+MIDDLE rotates light. ";
            Pe3do1.PeString.MultiSubTitles[1]    = "Key 0-9 fly down well/toggles ViewingMode| |Popup Menu size/hide annotation text. Zoom Rotate on Center.";

            // =======================================================================
            // Step 14 — Shared wireframe/surface/visual properties from base setup
            // =======================================================================
            Pe3do1.PeColor.SubsetColors[(int)SurfaceColors.WireFrame]    = Color.FromArgb(255, 225, 225, 225);
            Pe3do1.PeColor.SubsetColors[(int)SurfaceColors.SolidSurface] = Color.FromArgb(255, 159, 159, 159);

            Pe3do1.PeColor.BitmapGradientMode = true;
            Pe3do1.PeColor.QuickStyle         = QuickStyle.DarkNoBorder;
            Pe3do1.PeFont.Fixed               = true;
            Pe3do1.PeFont.FontSize            = Gigasoft.ProEssentials.Enums.FontSize.Large;
            Pe3do1.PeConfigure.PrepareImages  = true;
            Pe3do1.PeConfigure.CacheBmp       = true;
            Pe3do1.PeUserInterface.Allow.FocalRect = false;
            Pe3do1.PeConfigure.TextShadows    = TextShadows.BoldText;
            Pe3do1.PeFont.Label.Bold          = true;
            Pe3do1.PePlot.Option.DegreePrompting = true;

            Pe3do1.PeUserInterface.Scrollbar.MouseDraggingX = true;
            Pe3do1.PeUserInterface.Scrollbar.MouseDraggingY = true;

            Pe3do1.PeFunction.SetLight(0, 1.50F, -1.50F, 2.0F);
            Pe3do1.PeUserInterface.Scrollbar.ViewingHeight  = 16;
            Pe3do1.PeUserInterface.Scrollbar.DegreeOfRotation = 245;
            Pe3do1.PeLegend.Location                        = LegendLocation.Left;
            Pe3do1.PeLegend.ContourStyle                    = true;

            Pe3do1.PeConfigure.AntiAliasGraphics = true;
            Pe3do1.PeConfigure.AntiAliasText     = true;

            // Direct3D is required for Pe3do — provides hardware 3D acceleration
            Pe3do1.PeConfigure.RenderEngine = RenderEngine.Direct3D;

            // Force vertex rebuild ensures all annotation geometry is freshly computed
            Pe3do1.PeFunction.Force3dxVerticeRebuild       = true;
            Pe3do1.PeFunction.Force3dxAnnotVerticeRebuild  = true;

            // Unfreeze and render
            Pe3do1.Freeze = false;
            Pe3do1.PeFunction.ReinitializeResetImage();
            Pe3do1.Invalidate();
        }

        // -----------------------------------------------------------------------
        // Pe3do1_KeyDown — keys 0-9 start/stop animated flythrough
        //
        // Key mapping: WinForms Keys enum values 48-57 correspond to D0-D9
        // (the top-row number keys). nAnnotation = nKey - 48 gives well index 0-9.
        // (The WPF original used the WPF Key enum where D0-D9 are 34-43; the
        // WinForms Keys enum numbers them differently, so the offset changes.)
        //
        // First press of a key:
        //   - Moves camera to start of that well
        //   - Sets ViewingMode.DataLocation (camera looks at a specific 3D point)
        //   - Starts Timer1 at 25ms for smooth flythrough
        //   - Disables user rotation so drag doesn't fight the animation
        //
        // Pressing the same key again while animating:
        //   - Stops the timer and re-enables user rotation
        //   - Returns to ViewingMode.Center (camera orbits the scene center)
        //
        // Pressing a different key while animating:
        //   - Jumps to the new well and restarts the animation from its start
        // -----------------------------------------------------------------------
        void Pe3do1_KeyDown(object sender, KeyEventArgs e)
        {
            int nKey = (int)e.KeyCode;
            if (nKey < 48 || nKey > 57) return; // only process 0-9

            int nAnnotation = nKey - 48; // map key code to well index 0-9

            if (Pe3do1.PePlot.Option.ViewingMode != ViewingMode.DataLocation)
            {
                // Not currently in flythrough mode — start animation for this well
                float x = (float)Pe3do1.PeAnnotation.Graph.X[m_nAnnotationStartIndices[nAnnotation]];
                float y = (float)Pe3do1.PeAnnotation.Graph.Y[m_nAnnotationStartIndices[nAnnotation]];
                float z = (float)Pe3do1.PeAnnotation.Graph.Z[m_nAnnotationStartIndices[nAnnotation]];

                Pe3do1.PeFunction.SetViewingAt(x, y, z);
                Pe3do1.PePlot.Option.ViewingMode          = ViewingMode.DataLocation;
                Pe3do1.PeUserInterface.Menu.CustomMenuState[0, 0] = CustomMenuState.UnChecked;

                m_nCurrentAnnotation  = nAnnotation;
                m_nAnimationViewIndex = 0;
                Pe3do1.PePlot.Option.DxZoom = 2.0F; // zoom in for the flythrough

                if (nAnnotation < 3)
                    Pe3do1.PeUserInterface.Scrollbar.ViewingHeight = 85; // look downward for shallow wells

                if (Pe3do1.PeUserInterface.AutoRotation)
                    Pe3do1.PeUserInterface.AutoRotation = false;

                Pe3do1.PeUserInterface.Allow.Rotation = false; // prevent drag fighting animation

                Timer1.Interval = 25;
                Timer1.Start();
            }
            else
            {
                if (m_nCurrentAnnotation == nAnnotation)
                {
                    // Same key pressed again — stop animation and return to normal view
                    Pe3do1.PeAnnotation.Graph.HighLightAnnotationIndex = -1;
                    Timer1.Stop();
                    Pe3do1.PeUserInterface.Allow.Rotation = true;
                    m_nAnimationViewIndex                 = 0;
                    Pe3do1.PePlot.Option.ViewingMode      = ViewingMode.Center;
                    Pe3do1.PeUserInterface.Menu.CustomMenuState[0, 0] = CustomMenuState.Checked;
                    Pe3do1.PePlot.Option.DxZoom           = .2F;
                }
                else
                {
                    // Different key — switch to new well and restart animation
                    float x = (float)Pe3do1.PeAnnotation.Graph.X[m_nAnnotationStartIndices[nAnnotation]];
                    float y = (float)Pe3do1.PeAnnotation.Graph.Y[m_nAnnotationStartIndices[nAnnotation]];
                    float z = (float)Pe3do1.PeAnnotation.Graph.Z[m_nAnnotationStartIndices[nAnnotation]];

                    Pe3do1.PeFunction.SetViewingAt(x, y, z);
                    Pe3do1.PePlot.Option.ViewingMode          = ViewingMode.DataLocation;
                    Pe3do1.PeUserInterface.Menu.CustomMenuState[0, 0] = CustomMenuState.UnChecked;
                    m_nCurrentAnnotation  = nAnnotation;
                    m_nAnimationViewIndex = 0;

                    if (Pe3do1.PeUserInterface.AutoRotation)
                        Pe3do1.PeUserInterface.AutoRotation = false;

                    Pe3do1.PeUserInterface.Allow.Rotation = false;

                    Timer1.Interval = 25;
                    Timer1.Start();
                }
            }

            Pe3do1.Invalidate();
        }

        // -----------------------------------------------------------------------
        // Timer1_Tick — animation engine
        //
        // Fires every 25ms while a flythrough is active.
        //
        // Each tick:
        //   1. Checks if the user is dragging (any mouse button down) — if so,
        //      pauses the animation to prevent the timer and drag logic from
        //      modifying DegreeOfRotation simultaneously. (WPF used
        //      Mouse.Captured != null; the WinForms equivalent is
        //      Control.MouseButtons != MouseButtons.None.)
        //   2. Advances m_nAnimationViewIndex by 1
        //   3. Calls SetViewingAt() to move the camera to the next annotation point
        //   4. Highlights the current annotation point in the scene
        //   5. Increments DegreeOfRotation by 1 — this creates the spiral/roller-coaster
        //      rotation effect as the camera descends the well path
        //   6. Stops when the end of the well path is reached
        // -----------------------------------------------------------------------
        void Timer1_Tick(object sender, EventArgs e)
        {
            // Pause animation while user is dragging to prevent input conflict
            if (Control.MouseButtons != MouseButtons.None)
                return;

            m_nAnimationViewIndex++;

            // Check if we've reached the end of this well's path
            if (m_nAnimationViewIndex + m_nAnnotationStartIndices[m_nCurrentAnnotation]
                >= m_nAnnotationStartIndices[m_nCurrentAnnotation + 1])
            {
                Timer1.Stop();
                Pe3do1.PeUserInterface.Allow.Rotation = true;
                m_nCurrentAnnotation = -1;
                return;
            }

            // Move camera to next point along the well path
            int idx = m_nAnnotationStartIndices[m_nCurrentAnnotation] + m_nAnimationViewIndex;
            float x = (float)Pe3do1.PeAnnotation.Graph.X[idx];
            float y = (float)Pe3do1.PeAnnotation.Graph.Y[idx];
            float z = (float)Pe3do1.PeAnnotation.Graph.Z[idx];

            Pe3do1.PeFunction.SetViewingAt(x, y, z);

            // Highlight the current position on the well tube
            Pe3do1.PeAnnotation.Graph.HighLightAnnotationIndex = idx;

            // +1 degree per tick creates the roller-coaster rotation as we descend
            Pe3do1.PeUserInterface.Scrollbar.DegreeOfRotation =
                Pe3do1.PeUserInterface.Scrollbar.DegreeOfRotation + 1;

            Pe3do1.Invalidate();
        }

        // -----------------------------------------------------------------------
        // Pe3do1_MouseMove — hot spot detection for title bar readout
        //
        // GetHotSpot() returns the data point or annotation currently under
        // the mouse cursor. We display its coordinates in the window title bar.
        // For surface points: shows the Y (elevation) value and subset/point index.
        // For well annotations: shows the 3D XYZ coordinates.
        // -----------------------------------------------------------------------
        void Pe3do1_MouseMove(object sender, MouseEventArgs e)
        {
            Gigasoft.ProEssentials.Structs.HotSpotData ds = Pe3do1.PeFunction.GetHotSpot();

            if (ds.Type == HotSpotType.DataPoint)
            {
                this.Text = "Surface elevation: " + Pe3do1.PeData.Y[ds.Data1, ds.Data2].ToString("0.00")
                           + "   subset=" + ds.Data1 + "  point=" + ds.Data2;
            }
            else if (ds.Type == HotSpotType.Annotation && Pe3do1.PeAnnotation.Show)
            {
                this.Text = "Well  X=" + Pe3do1.PeAnnotation.Graph.X[ds.Data1].ToString("0.00")
                           + "  Z=" + Pe3do1.PeAnnotation.Graph.Z[ds.Data1].ToString("0.00")
                           + "  Y=" + Pe3do1.PeAnnotation.Graph.Y[ds.Data1].ToString("0.00");
            }
        }

        // -----------------------------------------------------------------------
        // Pe3do1_PeCustomTrackingDataText — tooltip for surface data points
        //
        // Fires when the cursor is over a surface data point.
        // Sets e.TrackingText with formatted Y value and grid coordinates.
        // -----------------------------------------------------------------------
        void Pe3do1_PeCustomTrackingDataText(object sender, Gigasoft.ProEssentials.EventArg.CustomTrackingDataTextEventArgs e)
        {
            Gigasoft.ProEssentials.Structs.HotSpotData ds = Pe3do1.PeFunction.GetHotSpot();

            if (ds.Type == HotSpotType.DataPoint)
            {
                e.TrackingText = String.Format("Surface data\nY={0:0.000}\nSubset:{1},  Point:{2}",
                    Pe3do1.PeData.Y[ds.Data1, ds.Data2], ds.Data1, ds.Data2);
            }
        }

        // -----------------------------------------------------------------------
        // Pe3do1_PeCustomTrackingOtherText — tooltip for well annotation points
        //
        // "Other" text fires for non-data hot spots (annotations, titles etc).
        // When hovering over a well tube annotation, shows the 3D XYZ coordinates
        // of the nearest annotation point in the tooltip.
        // -----------------------------------------------------------------------
        void Pe3do1_PeCustomTrackingOtherText(object sender, Gigasoft.ProEssentials.EventArg.CustomTrackingOtherTextEventArgs e)
        {
            if (!Pe3do1.PeAnnotation.Show) return;

            Gigasoft.ProEssentials.Structs.HotSpotData ds = Pe3do1.PeFunction.GetHotSpot();

            Pe3do1.PeUserInterface.Cursor.TrackingTooltipBkColor   = Color.FromArgb(0, 80, 80, 80);
            Pe3do1.PeUserInterface.Cursor.TrackingTooltipTextColor = Color.FromArgb(0, 245, 245, 245);

            if (ds.Type == HotSpotType.Annotation)
            {
                e.TrackingText = String.Format("Well data\nX={0:0.00}\nZ={1:0.00}\nY={2:0.00}",
                    Pe3do1.PeAnnotation.Graph.X[ds.Data1],
                    Pe3do1.PeAnnotation.Graph.Z[ds.Data1],
                    Pe3do1.PeAnnotation.Graph.Y[ds.Data1]);
            }
        }

        // -----------------------------------------------------------------------
        // Pe3do1_PeCustomMenu — "Zoom Rotate on Center" toggle
        //
        // Toggles between ViewingMode.Center (camera orbits the scene center,
        // standard rotation) and ViewingMode.DataLocation (camera looks at
        // a specific 3D point — used during flythrough animation).
        // The checkmark on the menu item reflects the current mode.
        // -----------------------------------------------------------------------
        void Pe3do1_PeCustomMenu(object sender, Gigasoft.ProEssentials.EventArg.CustomMenuEventArgs e)
        {
            if (e.MenuIndex == 0)
            {
                CustomMenuState n = Pe3do1.PeUserInterface.Menu.CustomMenuState[e.MenuIndex, 0];

                if (n == CustomMenuState.UnChecked)
                {
                    n = CustomMenuState.Checked;
                    Pe3do1.PePlot.Option.ViewingMode = ViewingMode.Center;
                    Pe3do1.PePlot.Option.DxZoom      = -1.2F;
                }
                else
                {
                    n = CustomMenuState.UnChecked;
                    Pe3do1.PePlot.Option.ViewingMode = ViewingMode.DataLocation;
                }

                Pe3do1.PeUserInterface.Menu.CustomMenuState[e.MenuIndex, 0] = n;
                Pe3do1.Invalidate();
            }
        }

        // -----------------------------------------------------------------------
        // MainForm_FormClosing — stop timer cleanly on exit
        // -----------------------------------------------------------------------
        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            Timer1.Stop();
        }
    }
}
