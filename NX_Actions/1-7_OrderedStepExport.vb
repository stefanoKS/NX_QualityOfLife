Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports Microsoft.VisualBasic
Imports NXOpen
Imports NXOpen.Assemblies
Imports NXOpen.Features
Imports NXOpen.UF

Module OrderedStepExport
    Private Const Title As String = "Ordered STEP Export"
    Private ReadOnly wireAndCsysTypes As Integer() = {
        UFConstants.UF_point_type, UFConstants.UF_line_type, UFConstants.UF_circle_type,
        UFConstants.UF_conic_type, UFConstants.UF_spline_type, UFConstants.UF_coordinate_system_type}

    Public Sub Main()
        Dim session As Session = Session.GetSession()
        Try
            Dim part As Part = session.Parts.Display
            If part Is Nothing Then Throw New InvalidOperationException("Open the part or assembly to export.")

            Dim prefix As String = Interaction.InputBox("Filename prefix (for example, DoorSeal)", Title).Trim()
            If prefix.Length = 0 Then Return
            If prefix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse
                System.Text.RegularExpressions.Regex.IsMatch(prefix, "^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *\.", System.Text.RegularExpressions.RegexOptions.IgnoreCase) Then
                Throw New ArgumentException("Enter a valid Windows filename prefix.")
            End If

            Dim folder As String = ChooseOutputFolder(UFSession.GetUFSession().Ui.GetDefaultParent())
            If folder Is Nothing Then Return
            Dim groups As List(Of List(Of NXObject)) = SelectGroups(prefix)
            If groups.Count = 0 Then Return
            ExportBatch(session, part, folder, prefix, groups)
            MessageBox.Show("Exported " & groups.Count.ToString() & " STEP file(s) to " & folder, Title)
        Catch ex As Exception
            MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Function FileNameFor(prefix As String, index As Integer) As String
        Return prefix & "_" & index.ToString(CultureInfo.InvariantCulture) & ".stp"
    End Function

    ' Use the Windows Common Item Dialog on both .NET Framework and newer NX runtimes.
    Private Function ChooseOutputFolder(owner As IntPtr) As String
        Const pickFolders As UInteger = &H20UI
        Const forceFileSystem As UInteger = &H40UI
        Const noChangeDir As UInteger = &H8UI
        Const userCancelled As Integer = &H800704C7
        Const fileSystemPath As UInteger = &H80058000UI
        Dim dialogType As Type = Type.GetTypeFromCLSID(New Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"), True)
        Dim picker As IFileDialog = DirectCast(Activator.CreateInstance(dialogType), IFileDialog)
        Dim result As IShellItem = Nothing
        Try
            Dim options As UInteger
            picker.GetOptions(options)
            picker.SetOptions(options Or pickFolders Or forceFileSystem Or noChangeDir)
            picker.SetTitle("Choose a folder for the numbered STEP files")
            picker.SetOkButtonLabel("Select Folder")
            Dim hr As Integer = picker.Show(owner)
            If hr = userCancelled Then Return Nothing
            Marshal.ThrowExceptionForHR(hr)
            picker.GetResult(result)
            Dim folder As String = Nothing
            result.GetDisplayName(fileSystemPath, folder)
            Return folder
        Finally
            If result IsNot Nothing Then Marshal.ReleaseComObject(result)
            Marshal.ReleaseComObject(picker)
        End Try
    End Function

    ' Shell interfaces use vtable order. Declare all slots up to the last method used.
    <ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Private Interface IFileDialog
        <PreserveSig> Function Show(owner As IntPtr) As Integer
        Sub SetFileTypes(count As UInteger, filters As IntPtr)
        Sub SetFileTypeIndex(index As UInteger)
        Sub GetFileTypeIndex(ByRef index As UInteger)
        Sub Advise(events As IntPtr, ByRef cookie As UInteger)
        Sub Unadvise(cookie As UInteger)
        Sub SetOptions(options As UInteger)
        Sub GetOptions(ByRef options As UInteger)
        Sub SetDefaultFolder(folder As IShellItem)
        Sub SetFolder(folder As IShellItem)
        Sub GetFolder(ByRef folder As IShellItem)
        Sub GetCurrentSelection(ByRef item As IShellItem)
        Sub SetFileName(<MarshalAs(UnmanagedType.LPWStr)> name As String)
        Sub GetFileName(<MarshalAs(UnmanagedType.LPWStr)> ByRef name As String)
        Sub SetTitle(<MarshalAs(UnmanagedType.LPWStr)> title As String)
        Sub SetOkButtonLabel(<MarshalAs(UnmanagedType.LPWStr)> label As String)
        Sub SetFileNameLabel(<MarshalAs(UnmanagedType.LPWStr)> label As String)
        Sub GetResult(ByRef item As IShellItem)
    End Interface

    <ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Private Interface IShellItem
        Sub BindToHandler(context As IntPtr, ByRef handler As Guid, ByRef iid As Guid, ByRef result As IntPtr)
        Sub GetParent(ByRef parent As IShellItem)
        Sub GetDisplayName(kind As UInteger, <MarshalAs(UnmanagedType.LPWStr)> ByRef name As String)
    End Interface

    Private Function SelectGroups(prefix As String) As List(Of List(Of NXObject))
        Dim groups As New List(Of List(Of NXObject))()
        Dim masks As New List(Of Selection.MaskTriple) From {
            New Selection.MaskTriple(UFConstants.UF_component_type, 0, 0),
            New Selection.MaskTriple(UFConstants.UF_feature_type, UFConstants.UF_all_subtype, 0),
            New Selection.MaskTriple(UFConstants.UF_solid_type, 0, UFConstants.UF_UI_SEL_FEATURE_ANY_FACE),
            New Selection.MaskTriple(UFConstants.UF_solid_type, 0, UFConstants.UF_UI_SEL_FEATURE_ANY_EDGE),
            New Selection.MaskTriple(UFConstants.UF_solid_type, 0, UFConstants.UF_UI_SEL_FEATURE_SOLID_BODY),
            New Selection.MaskTriple(UFConstants.UF_solid_type, 0, UFConstants.UF_UI_SEL_FEATURE_SHEET_BODY)}
        For Each kind As Integer In wireAndCsysTypes
            masks.Add(New Selection.MaskTriple(kind, UFConstants.UF_all_subtype, 0))
        Next
        Do
            Dim selected As TaggedObject() = Nothing
            Dim name As String = FileNameFor(prefix, groups.Count + 1)
            Dim response As Selection.Response = UI.GetUI().SelectionManager.SelectTaggedObjects(
                "Select geometry, coordinate systems or components for this file, then click OK.", name,
                Selection.SelectionScope.AnyInAssembly, Selection.SelectionAction.ClearAndEnableSpecific,
                True, False, masks.ToArray(), selected)
            If response = Selection.Response.Ok AndAlso selected IsNot Nothing Then
                Dim group As New List(Of NXObject)()
                For Each item As TaggedObject In selected
                    group.Add(DirectCast(item, NXObject))
                Next
                If group.Count = 0 Then Continue Do
                groups.Add(group)
            ElseIf groups.Count = 0 Then
                Return groups
            End If
            Select Case ChooseGroupAction(prefix, groups)
                Case DialogResult.OK
                    Return groups
                Case DialogResult.Cancel
                    groups.Clear()
                    Return groups
            End Select
        Loop
    End Function

    Private Function ChooseGroupAction(prefix As String, groups As List(Of List(Of NXObject))) As DialogResult
        Using dialog As New Form()
            dialog.Text = Title
            dialog.AutoSize = True
            dialog.AutoSizeMode = AutoSizeMode.GrowAndShrink
            dialog.FormBorderStyle = FormBorderStyle.FixedDialog
            dialog.StartPosition = FormStartPosition.CenterParent
            dialog.MinimizeBox = False
            dialog.MaximizeBox = False
            Dim panel As New TableLayoutPanel With {.AutoSize = True, .Padding = New Padding(12)}
            Dim summary As New ListBox With {.Width = 380, .Height = 110, .HorizontalScrollbar = True}
            For i As Integer = 0 To groups.Count - 1
                summary.Items.Add(FileNameFor(prefix, i + 1) & "   (" & groups(i).Count.ToString() & " selected)")
            Next
            summary.TopIndex = summary.Items.Count - 1
            panel.Controls.Add(New Label With {.AutoSize = True, .Text = "Files queued for export"}, 0, 0)
            panel.Controls.Add(summary, 0, 1)
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True}
            Dim nextButton As New Button With {.Text = "Next", .DialogResult = DialogResult.Retry}
            Dim export As New Button With {.Text = "Export", .DialogResult = DialogResult.OK}
            Dim cancel As New Button With {.Text = "Cancel", .DialogResult = DialogResult.Cancel}
            buttons.Controls.AddRange(New Control() {nextButton, export, cancel})
            panel.Controls.Add(buttons, 0, 2)
            dialog.Controls.Add(panel)
            dialog.AcceptButton = nextButton
            dialog.CancelButton = cancel
            NXOpenUI.FormUtilities.ReparentForm(dialog)
            Return dialog.ShowDialog()
        End Using
    End Function

    Private Sub ExportBatch(session As Session, part As Part, folder As String, prefix As String, groups As List(Of List(Of NXObject)))
        For i As Integer = 1 To groups.Count
            Dim target As String = Path.Combine(folder, FileNameFor(prefix, i))
            If File.Exists(target) OrElse Directory.Exists(target) Then
                Throw New IOException(target & " already exists. Choose another prefix or folder.")
            End If
        Next

        Dim settings As String = Path.Combine(session.GetEnvironmentVariableValue("STEP214UG_DIR"), "ugstep214.def")
        If Not File.Exists(settings) Then Throw New FileNotFoundException("STEP AP214 settings file is missing: " & settings)
        ' The translator can generate logs and partial output. Publish each completed file with a no-overwrite move.
        Dim staging As String = Path.Combine(folder, ".nx-step-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(staging)
        Dim completed As Integer = 0
        Try
            For Each group As List(Of NXObject) In groups
                Dim name As String = FileNameFor(prefix, completed + 1)
                Dim staged As String = Path.Combine(staging, name)
                ExportOne(session, part, group, staged, settings)
                File.Move(staged, Path.Combine(folder, name))
                completed += 1
            Next
        Catch ex As Exception
            Throw New IOException("Stopped at " & FileNameFor(prefix, completed + 1) & ". " &
                completed.ToString() & " file(s) exported to " & folder & "." & Environment.NewLine & ex.Message, ex)
        Finally
            Try
                Directory.Delete(staging, True)
            Catch ex As IOException
                session.ListingWindow.Open()
                session.ListingWindow.WriteLine("NX left temporary export files in " & staging)
            End Try
        End Try
    End Sub

    Private Sub ExportOne(session As Session, part As Part, group As List(Of NXObject), output As String, settings As String)
        Dim geometry As New List(Of NXObject)()
        For Each item As NXObject In group
            Dim countBefore As Integer = geometry.Count
            If TypeOf item Is Component Then
                CollectOccurrenceGeometry(DirectCast(item, Component), geometry)
            ElseIf TypeOf item Is Feature Then
                CollectFeatureGeometry(DirectCast(item, Feature), geometry)
            Else
                geometry.Add(item)
            End If
            If geometry.Count = countBefore Then Throw New InvalidOperationException("No exportable STEP geometry in " & item.JournalIdentifier)
        Next
        Dim temporary As Boolean = geometry.Exists(Function(item) TypeOf item Is Face OrElse TypeOf item Is Edge)
        If Not temporary Then
            WriteGeometry(session, part, geometry, output, settings)
            Return
        End If

        ' NX exports the whole parent body for a direct face or edge selection.
        ' Extract standalone geometry in display-part coordinates only for this translation.
        Dim previousWork As Part = session.Parts.Work
        Dim previousComponent As Component = session.Parts.WorkComponent
        If previousWork IsNot part Then session.Parts.SetWork(part)
        Try
            Dim mark As Session.UndoMarkId = session.SetUndoMark(Session.MarkVisibility.Invisible, Title)
            Try
                Dim extracted As New Dictionary(Of Tag, NXObject)()
                For i As Integer = 0 To geometry.Count - 1
                    Dim item As NXObject = geometry(i)
                    If Not (TypeOf item Is Face OrElse TypeOf item Is Edge) Then Continue For
                    If Not extracted.ContainsKey(item.Tag) Then
                        Dim result As Tag
                        If TypeOf item Is Face Then
                            UFSession.GetUFSession().Modl.ExtractFace(item.Tag, 0, result)
                        Else
                            UFSession.GetUFSession().Modl.CreateCurveFromEdge(item.Tag, result)
                        End If
                        extracted.Add(item.Tag, DirectCast(NXOpen.Utilities.NXObjectManager.Get(result), NXObject))
                    End If
                    geometry(i) = extracted(item.Tag)
                Next
                WriteGeometry(session, part, geometry, output, settings)
            Finally
                session.UndoToMark(mark, Nothing)
                session.DeleteUndoMark(mark, Nothing)
            End Try
        Finally
            If previousWork IsNot part Then
                If previousComponent Is Nothing Then
                    session.Parts.SetWork(previousWork)
                Else
                    Dim status As PartLoadStatus = Nothing
                    session.Parts.SetWorkComponent(previousComponent, PartCollection.RefsetOption.PreserveRefset,
                        PartCollection.WorkComponentOption.Given, status)
                    If status IsNot Nothing Then status.Dispose()
                End If
            End If
        End Try
    End Sub

    Private Sub CollectFeatureGeometry(feature As Feature, geometry As List(Of NXObject))
        If TypeOf feature Is DatumCsys Then
            Dim csys, origin As Tag
            Dim axes As Tag() = Nothing
            Dim planes As Tag() = Nothing
            UFSession.GetUFSession().Modl.AskDatumCsysComponents(feature.Tag, csys, origin, axes, planes)
            geometry.Add(DirectCast(NXOpen.Utilities.NXObjectManager.Get(csys), CartesianCoordinateSystem))
        ElseIf TypeOf feature Is SketchFeature Then
            geometry.AddRange(DirectCast(feature, SketchFeature).Sketch.GetAllGeometry())
        Else
            If TypeOf feature Is BodyFeature Then geometry.AddRange(feature.GetBodies())
            For Each item As NXObject In feature.GetEntities()
                If TypeOf item Is Curve OrElse TypeOf item Is NXOpen.Point OrElse TypeOf item Is CartesianCoordinateSystem Then geometry.Add(item)
                If TypeOf item Is Sketch Then geometry.AddRange(DirectCast(item, Sketch).GetAllGeometry())
            Next
        End If
    End Sub

    Private Sub WriteGeometry(session As Session, part As Part, geometry As List(Of NXObject), output As String, settings As String)
        Dim writer As StepCreator = session.DexManager.CreateStepCreator()
        Dim required As New List(Of String)()
        Try
            writer.ExportAs = StepCreator.ExportAsOption.Ap214
            writer.SettingsFile = settings
            writer.ExportFrom = StepCreator.ExportFromOption.DisplayPart
            writer.InputFile = part.FullPath
            writer.OutputFile = output
            writer.ExportExtRef = False
            writer.FileSaveFlag = False
            writer.LayerMask = "1-256"
            writer.ObjectTypes.Solids = True
            writer.ObjectTypes.Surfaces = True
            writer.ObjectTypes.Curves = True
            writer.ObjectTypes.Csys = True
            writer.ExportSelectionBlock.SelectionScope = ObjectSelector.Scope.SelectedObjects
            Dim included As New Dictionary(Of Tag, Boolean)()
            For Each item As NXObject In geometry
                If included.ContainsKey(item.Tag) Then Continue For
                Dim marker As String
                If TypeOf item Is Body Then
                    marker = "=ADVANCED_FACE("
                ElseIf TypeOf item Is CartesianCoordinateSystem Then
                    marker = "=CONSTRUCTIVE_GEOMETRY_REPRESENTATION("
                ElseIf TypeOf item Is Curve OrElse TypeOf item Is NXOpen.Point Then
                    marker = "=GEOMETRIC_CURVE_SET("
                Else
                    Throw New InvalidOperationException("Unsupported STEP selection: " & item.JournalIdentifier)
                End If
                If Not required.Contains(marker) Then required.Add(marker)
                If Not writer.ExportSelectionBlock.SelectionComp.Add(item) Then Throw New InvalidOperationException("NX could not export " & item.JournalIdentifier)
                included.Add(item.Tag, True)
            Next
            writer.ProcessHoldFlag = True
            writer.Commit()
        Finally
            writer.Destroy()
        End Try
        For Each line As String In File.ReadLines(output)
            For i As Integer = required.Count - 1 To 0 Step -1
                If line.IndexOf(required(i), StringComparison.OrdinalIgnoreCase) >= 0 Then required.RemoveAt(i)
            Next
            If required.Count = 0 Then Return
        Next
        Throw New IOException("The STEP translator omitted selected geometry. Missing STEP entity: " & required(0).Trim("="c, "("c))
    End Sub

    Private Sub CollectOccurrenceGeometry(component As Component, geometry As List(Of NXObject))
        If component.IsSuppressed Then Return
        Dim prototype As Part = TryCast(component.Prototype, Part)
        If prototype Is Nothing Then Throw New InvalidOperationException("Load component " & component.DisplayName & " before exporting.")
        If Not prototype.IsFullyLoaded Then
            Using status As PartLoadStatus = prototype.LoadThisPartFully()
                If Not prototype.IsFullyLoaded Then Throw New InvalidOperationException("Could not fully load " & component.DisplayName)
            End Using
        End If
        Dim uf As UFSession = UFSession.GetUFSession()
        Dim member As Tag = Tag.Null
        Do
            uf.Assem.CycleObjsInComp(component.Tag, member)
            If member = Tag.Null Then Exit Do
            Dim objectType, subtype As Integer
            uf.Obj.AskTypeAndSubtype(member, objectType, subtype)
            If (objectType = UFConstants.UF_solid_type AndAlso subtype = UFConstants.UF_solid_body_subtype) OrElse
                Array.IndexOf(wireAndCsysTypes, objectType) >= 0 Then
                geometry.Add(DirectCast(NXOpen.Utilities.NXObjectManager.Get(member), NXObject))
            End If
        Loop
        For Each child As Component In component.GetChildren()
            CollectOccurrenceGeometry(child, geometry)
        Next
    End Sub

    Public Function GetUnloadOption(dummy As String) As Integer
        Return CInt(Session.LibraryUnloadOption.Immediately)
    End Function
End Module
