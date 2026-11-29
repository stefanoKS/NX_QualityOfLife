Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Windows.Forms
Imports NXOpen
Imports NXOpen.Features
Imports NXOpen.UF

' NX 2406 journal. Run in Modeling with a work part displayed.
Module CropBodiesAtCsys
    Private Const Title As String = "Crop Bodies at CSYS"
    Private Const IntersectionGap As Integer = 670362

    Public Sub Main()
        Dim s As Session = Session.GetSession()
        Try
            Dim part As Part = s.Parts.Work
            If part Is Nothing OrElse part IsNot s.Parts.Display Then
                Throw New InvalidOperationException("Display the work part containing the CSYS and body features.")
            End If
            Dim centers As FeatureGroup = Nothing
            Dim target As Feature = Nothing
            Dim diameter As Double
            If Not ChooseInputs(part, centers, target, diameter) Then Return
            Dim summary As String = RunBatch(part, centers, target, diameter)
            MessageBox.Show(summary, Title, MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Function ChooseInputs(part As Part, ByRef centers As FeatureGroup, ByRef target As Feature,
                                  ByRef diameter As Double) As Boolean
        Dim groups As New List(Of FeatureGroup)()
        Dim targets As New List(Of Feature)()
        For Each f As Feature In part.Features
            If f.Suppressed OrElse f.IsInternal Then Continue For
            If TypeOf f Is FeatureGroup Then groups.Add(DirectCast(f, FeatureGroup))
        Next
        If groups.Count = 0 Then Throw New InvalidOperationException("The work part has no active feature groups.")
        targets.AddRange(groups.ToArray())
        For Each f As Feature In part.Features
            If Not f.Suppressed AndAlso Not f.IsInternal AndAlso Not TypeOf f Is FeatureGroup Then targets.Add(f)
        Next
        Using dialog As New Form()
            dialog.Text = Title
            dialog.ClientSize = New System.Drawing.Size(560, 235)
            dialog.FormBorderStyle = FormBorderStyle.FixedDialog
            dialog.StartPosition = FormStartPosition.CenterParent
            dialog.MaximizeBox = False
            dialog.MinimizeBox = False
            Dim csysChoice As New ComboBox With {.Left = 12, .Top = 31, .Width = 535, .DropDownStyle = ComboBoxStyle.DropDownList}
            Dim targetChoice As New ComboBox With {.Left = 12, .Top = 91, .Width = 535, .DropDownStyle = ComboBoxStyle.DropDownList}
            For Each g As FeatureGroup In groups
                csysChoice.Items.Add(FeatureLabel(g))
            Next
            For Each f As Feature In targets
                targetChoice.Items.Add(FeatureLabel(f))
            Next
            Dim size As New TextBox With {.Left = 12, .Top = 151, .Width = 125, .Text = "80"}
            Dim ok As New Button With {.Left = 375, .Top = 193, .Text = "Crop", .DialogResult = DialogResult.OK}
            Dim cancel As New Button With {.Left = 466, .Top = 193, .Text = "Cancel", .DialogResult = DialogResult.Cancel}
            dialog.Controls.AddRange(New Control() {
                New Label With {.Left = 12, .Top = 10, .AutoSize = True, .Text = "Datum CSYS feature group"}, csysChoice,
                New Label With {.Left = 12, .Top = 70, .AutoSize = True, .Text = "Sheet / solid body feature or feature group"}, targetChoice,
                New Label With {.Left = 12, .Top = 130, .AutoSize = True, .Text = "Sphere diameter (" & part.UnitCollection.GetBase("Length").Symbol & ")"}, size, ok, cancel})
            dialog.AcceptButton = ok
            dialog.CancelButton = cancel
            NXOpenUI.FormUtilities.ReparentForm(dialog)
            Do While dialog.ShowDialog() = DialogResult.OK
                If csysChoice.SelectedIndex >= 0 AndAlso targetChoice.SelectedIndex >= 0 AndAlso
                    Double.TryParse(size.Text, NumberStyles.Float, CultureInfo.CurrentCulture, diameter) AndAlso
                    diameter > 0 AndAlso Not Double.IsInfinity(diameter) Then
                    centers = groups(csysChoice.SelectedIndex)
                    target = targets(targetChoice.SelectedIndex)
                    Return True
                End If
                MessageBox.Show("Choose both inputs and enter a positive, finite diameter.", Title, MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Loop
        End Using
        Return False
    End Function

    Private Function FeatureLabel(f As Feature) As String
        Return f.Name & "  [" & f.GetFeatureName() & "]"
    End Function

    Private Function Members(root As Feature) As List(Of Feature)
        Dim result As New List(Of Feature)()
        Dim pending As New Queue(Of Feature)()
        Dim seen As New Dictionary(Of Tag, Boolean)()
        pending.Enqueue(root)
        While pending.Count > 0
            Dim f As Feature = pending.Dequeue()
            If f.Suppressed OrElse seen.ContainsKey(f.Tag) Then Continue While
            seen.Add(f.Tag, True)
            Dim group As FeatureGroup = TryCast(f, FeatureGroup)
            If group Is Nothing Then
                result.Add(f)
            Else
                Dim children As Feature() = Nothing
                group.GetMembers(children)
                For Each child As Feature In children
                    pending.Enqueue(child)
                Next
            End If
        End While
        Return result
    End Function

    Private Function RunBatch(part As Part, centers As FeatureGroup, target As Feature, diameter As Double) As String
        Dim tolerance As Double
        UFSession.GetUFSession().Modl.AskDistanceToleranceOfPart(part.Tag, tolerance)
        Dim radius As Double = diameter / 2
        If radius <= tolerance Then Throw New ArgumentException("The sphere radius must exceed the part modeling tolerance.")
        Dim datums As New List(Of DatumCsys)()
        For Each f As Feature In Members(centers)
            If TypeOf f Is DatumCsys Then datums.Add(DirectCast(f, DatumCsys))
        Next
        Dim bodies As New Dictionary(Of Tag, Body)()
        For Each f As Feature In Members(target)
            For Each body As Body In f.GetBodies()
                If Not body.IsOccurrence AndAlso (body.IsSheetBody OrElse body.IsSolidBody) Then bodies(body.Tag) = body
            Next
        Next
        If datums.Count = 0 Then Throw New ArgumentException("The selected CSYS group contains no active datum CSYS features.")
        If bodies.Count = 0 Then Throw New ArgumentException("The target contains no active sheet or solid bodies.")

        Dim s As Session = Session.GetSession()
        s.ListingWindow.Open()
        Dim batch As Session.UndoMarkId = s.SetUndoMark(Session.MarkVisibility.Visible, Title)
        Dim cropped As New Dictionary(Of Tag, Body)()
        Dim made As Integer = 0, empty As Integer = 0, boxPairs As Integer = 0
        Dim failures As New List(Of String)()
        Try
            For Each datum As DatumCsys In datums
                Dim station As Session.UndoMarkId = s.SetUndoMark(Session.MarkVisibility.Invisible, "Crop station")
                Dim startCount As Integer = made
                Dim center As Point = CreateCenter(part, datum)
                Dim sphereDiameter As Expression = Nothing
                Dim sphere As Body = MakeSphere(part, center, diameter, sphereDiameter)
                For Each source As Body In bodies.Values
                    Dim pair As Session.UndoMarkId = s.SetUndoMark(Session.MarkVisibility.Invisible, "Crop one body")
                    Dim description As String = FeatureLabel(datum) & " / " & source.JournalIdentifier
                    Try
                        Dim usedBox As Boolean = False
                        Dim result As Feature = CropOne(part, source, sphere, center, radius, tolerance, sphereDiameter, usedBox)
                        If result Is Nothing Then
                            empty += 1
                        Else
                            result.SetName(If(usedBox, "CROP_BOX_CSYS_", "CROP_CSYS_") & datum.Timestamp.ToString() & "_BODY_" & source.Tag.ToString())
                            Dim pieces As Body() = result.GetBodies()
                            For Each piece As Body In pieces
                                piece.Unblank()
                            Next
                            made += pieces.Length
                            cropped(source.Tag) = source
                            If usedBox Then
                                boxPairs += 1
                                s.ListingWindow.WriteLine("Used an inscribed box for " & description & " after NX 670362 (intersection gaps).")
                            End If
                        End If
                    Catch ex As Exception
                        s.UndoToMark(pair, Nothing)
                        Dim detail As String = description & " | " & ErrorDetail(ex)
                        failures.Add(detail)
                        s.ListingWindow.WriteLine("Failed " & detail)
                    End Try
                    s.DeleteUndoMark(pair, Nothing)
                Next
                If startCount = made Then
                    s.UndoToMark(station, Nothing)
                Else
                    sphere.Blank()
                End If
                s.DeleteUndoMark(station, Nothing)
            Next
            For Each source As Body In cropped.Values
                source.Blank()
            Next
            If made = 0 Then
                s.UndoToMark(batch, Nothing)
                s.DeleteUndoMark(batch, Nothing)
            End If
        Catch
            s.UndoToMark(batch, Nothing)
            s.DeleteUndoMark(batch, Nothing)
            Throw
        End Try
        Dim summary As String = String.Format("Created {0} cropped bodies across {1} CSYS locations. Box fallback pairs: {2}. Empty or tangent pairs: {3}. Failed pairs: {4}.", made, datums.Count, boxPairs, empty, failures.Count)
        s.ListingWindow.WriteLine(summary)
        If failures.Count > 0 Then summary &= Environment.NewLine & Environment.NewLine & failures(0)
        If failures.Count > 1 Then summary &= Environment.NewLine & "See the Listing Window for all failed pairs."
        Return summary
    End Function

    Private Function CreateCenter(part As Part, datum As DatumCsys) As Point
        For Each obj As NXObject In datum.GetEntities()
            Dim csys As CartesianCoordinateSystem = TryCast(obj, CartesianCoordinateSystem)
            If csys Is Nothing Then Continue For
            Dim zero As Scalar = part.Scalars.CreateScalar(0, Scalar.DimensionalityType.Length, SmartObject.UpdateOption.WithinModeling)
            Return part.Points.CreatePoint(csys, zero, zero, zero, SmartObject.UpdateOption.WithinModeling)
        Next
        Throw New InvalidOperationException("No coordinate system found in " & FeatureLabel(datum))
    End Function

    Private Function MakeSphere(part As Part, center As Point, diameter As Double, ByRef size As Expression) As Body
        Dim b As SphereBuilder = part.Features.CreateSphereBuilder(Nothing)
        Try
            b.Type = SphereBuilder.Types.CenterPointAndDiameter
            b.CenterPoint = center
            b.ParentAssociativity = True
            b.BooleanOption.Type = GeometricUtilities.BooleanOperation.BooleanType.Create
            b.Diameter.RightHandSide = diameter.ToString("R", CultureInfo.InvariantCulture)
            Dim result As Feature = b.CommitFeature()
            size = b.Diameter
            Return result.GetBodies()(0)
        Finally
            b.Destroy()
        End Try
    End Function

    Private Function RadialDistance(part As Part, center As Point, body As Body, kind As MeasureManager.MeasureType) As Double
        Using measure As MeasureDistance = part.MeasureManager.NewDistance(part.UnitCollection.GetBase("Length"), kind, center, body)
            Dim d As Double = measure.Value
            If Double.IsNaN(d) OrElse Double.IsInfinity(d) OrElse d < 0 Then Throw New InvalidOperationException("Invalid radial distance from NX.")
            Return d
        End Using
    End Function

    Private Function CropOne(part As Part, source As Body, sphere As Body, center As Point, radius As Double, tol As Double,
                             diameter As Expression, ByRef usedBox As Boolean) As Feature
        ' Distance to a solid's faces can be positive even when it encloses the cutter.
        Dim containment As Integer = 2
        Dim p As Point3d = center.Coordinates
        If source.IsSolidBody Then UFSession.GetUFSession().Modl.AskPointContainment(New Double() {p.X, p.Y, p.Z}, source.Tag, containment)
        If containment = 2 AndAlso RadialDistance(part, center, source, MeasureManager.MeasureType.Minimum) >= radius - tol Then Return Nothing
        If RadialDistance(part, center, source, MeasureManager.MeasureType.Maximum) <= radius Then Return CopyBody(part, source)
        If source.IsSolidBody Then
            Dim solid As Feature = IntersectBodies(part, source, sphere, tol, True)
            CheckInside(part, solid, source, sphere, center, radius, tol)
            Return solid
        End If

        Dim copy As Body = CopyBody(part, source).GetBodies()(0)
        Dim s As Session = Session.GetSession()
        Dim direction As Session.UndoMarkId = s.SetUndoMark(Session.MarkVisibility.Invisible, "Sheet trim direction")
        Dim firstError As String = ""
        Dim intersectionGapSeen As Boolean = False
        Try
            For Each reverse As Boolean In New Boolean() {False, True}
                Try
                    Dim sheet As Feature = TrimSheet(part, copy, sphere, reverse, tol)
                    CheckInside(part, sheet, source, sphere, center, radius, tol)
                    Return sheet
                Catch ex As Exception
                    s.UndoToMark(direction, Nothing)
                    Dim nx As NXException = TryCast(ex, NXException)
                    If nx IsNot Nothing AndAlso nx.ErrorCode = IntersectionGap Then intersectionGapSeen = True
                    If reverse Then
                        If intersectionGapSeen Then Exit For
                        Throw New InvalidOperationException("Sheet trim failed in both directions. " & firstError & " / " & ErrorDetail(ex), ex)
                    End If
                    firstError = ErrorDetail(ex)
                End Try
            Next
        Finally
            s.DeleteUndoMark(direction, Nothing)
        End Try
        ' The trim attempts were undone. Consume the independent sheet copy in this Boolean.
        Try
            Dim box As Body = MakeInscribedBox(part, center, diameter)
            Dim patch As Feature = IntersectBodies(part, copy, box, tol, False)
            CheckInside(part, patch, source, box, center, radius, tol)
            box.Blank()
            usedBox = True
            Return patch
        Catch ex As Exception
            Throw New InvalidOperationException("Sphere trim reported intersection gaps (NX 670362). Inscribed box recovery failed: " & ErrorDetail(ex), ex)
        End Try
    End Function

    Private Function ErrorDetail(ex As Exception) As String
        Dim nx As NXException = TryCast(ex, NXException)
        If nx Is Nothing Then Return ex.Message
        Return "NX " & nx.ErrorCode.ToString() & " " & nx.Message
    End Function

    Private Function MakeInscribedBox(part As Part, center As Point, diameter As Expression) As Body
        ' The space diagonal is the sphere diameter. Link the corner and side lengths to it.
        Dim update As SmartObject.UpdateOption = SmartObject.UpdateOption.WithinModeling
        Dim cornerDirection As Direction = part.Directions.CreateDirection(New Point3d(0, 0, 0), New Vector3d(-1, -1, -1), update)
        Dim radius As Expression = part.Expressions.CreateSystemExpressionWithUnits(diameter.Name & " / 2", diameter.Units)
        Dim distance As Scalar = part.Scalars.CreateScalarExpression(radius, Scalar.DimensionalityType.Length, update)
        Dim offset As Offset = part.Offsets.CreateOffset(cornerDirection, distance, update)
        Dim corner As Point = part.Points.CreatePoint(offset, center, update)
        Dim edge As String = diameter.Name & " / sqrt(3)"
        Dim b As BlockFeatureBuilder = part.Features.CreateBlockFeatureBuilder(Nothing)
        Try
            b.SetOrientation(New Vector3d(1, 0, 0), New Vector3d(0, 1, 0))
            b.SetOriginAndLengths(corner.Coordinates, edge, edge, edge)
            b.ParentAssociativity = True
            b.OriginPoint = corner
            Return b.CommitFeature().GetBodies()(0)
        Finally
            b.Destroy()
        End Try
    End Function

    Private Sub CheckInside(part As Part, result As Feature, source As Body, sphere As Body, center As Point, radius As Double, tol As Double)
        Dim pieces As Body() = result.GetBodies()
        If pieces.Length = 0 Then Throw New InvalidOperationException("NX returned no result bodies.")
        For Each piece As Body In pieces
            If piece.Tag = source.Tag OrElse piece.Tag = sphere.Tag OrElse piece.IsSolidBody <> source.IsSolidBody Then
                Throw New InvalidOperationException("NX did not create an independent body of the expected type.")
            End If
            If RadialDistance(part, center, piece, MeasureManager.MeasureType.Maximum) > radius + tol Then
                Throw New InvalidOperationException("The result extends outside the sphere.")
            End If
        Next
    End Sub

    Private Sub SetBodyRule(part As Part, collector As ScCollector, body As Body)
        Dim options As SelectionIntentRuleOptions = part.ScRuleFactory.CreateRuleOptions()
        Try
            options.SetSelectedFromInactive(False)
            Dim rule As BodyDumbRule = part.ScRuleFactory.CreateRuleBodyDumb(New Body() {body}, True, options)
            collector.ReplaceRules(New SelectionIntentRule() {rule}, False)
        Finally
            options.Dispose()
        End Try
    End Sub

    Private Function CopyBody(part As Part, source As Body) As Feature
        Dim b As ExtractFaceBuilder = part.Features.CreateExtractFaceBuilder(Nothing)
        Try
            b.Type = ExtractFaceBuilder.ExtractType.Body
            b.ParentPart = ExtractFaceBuilder.ParentPartType.WorkPart
            b.Associative = True
            b.HideOriginal = False
            SetBodyRule(part, b.ExtractBodyCollector, source)
            Dim result As Feature = b.CommitFeature()
            Dim bodies As Body() = result.GetBodies()
            If bodies.Length <> 1 OrElse bodies(0).Tag = source.Tag OrElse bodies(0).IsSolidBody <> source.IsSolidBody Then
                Throw New InvalidOperationException("Extract Body did not create an independent copy.")
            End If
            Return result
        Finally
            b.Destroy()
        End Try
    End Function

    Private Function IntersectBodies(part As Part, source As Body, tool As Body, tol As Double, keepSource As Boolean) As Feature
        Dim b As BooleanBuilder = part.Features.CreateBooleanBuilderUsingCollector(Nothing)
        Try
            b.Operation = Feature.BooleanType.Intersect
            b.CopyTargets = keepSource
            b.CopyTools = True
            b.Tolerance = tol
            b.TargetBodyCollector = part.ScCollectors.CreateCollector()
            b.ToolBodyCollector = part.ScCollectors.CreateCollector()
            SetBodyRule(part, b.TargetBodyCollector, source)
            SetBodyRule(part, b.ToolBodyCollector, tool)
            Return b.CommitFeature()
        Finally
            b.Destroy()
        End Try
    End Function

    Private Function TrimSheet(part As Part, copy As Body, sphere As Body, reverse As Boolean, tol As Double) As Feature
        Dim b As TrimBody2Builder = part.Features.CreateTrimBody2Builder(Nothing)
        Try
            b.Tolerance = tol
            b.TargetBodyCollector = part.ScCollectors.CreateCollector()
            SetBodyRule(part, b.TargetBodyCollector, copy)
            b.BooleanTool.ToolOption = GeometricUtilities.BooleanToolBuilder.BooleanToolType.FaceOrPlane
            b.BooleanTool.ReverseDirection = reverse
            Dim rule As FaceBodyRule = part.ScRuleFactory.CreateRuleFaceBody(sphere)
            b.BooleanTool.FacePlaneTool.ToolFaces.FaceCollector.ReplaceRules(New SelectionIntentRule() {rule}, False)
            Return b.CommitFeature()
        Finally
            b.Destroy()
        End Try
    End Function

    Public Function GetUnloadOption(dummy As String) As Integer
        Return CInt(Session.LibraryUnloadOption.Immediately)
    End Function
End Module
