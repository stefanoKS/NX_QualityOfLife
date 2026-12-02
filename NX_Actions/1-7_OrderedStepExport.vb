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
Imports NXOpen.UF

Module OrderedStepExport
    Private Const Title As String = "Ordered STEP Export"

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
        Dim masks As Selection.MaskTriple() = {
            New Selection.MaskTriple(UFConstants.UF_component_type, 0, 0),
            New Selection.MaskTriple(UFConstants.UF_solid_type, 0, UFConstants.UF_UI_SEL_FEATURE_SOLID_BODY),
            New Selection.MaskTriple(UFConstants.UF_solid_type, 0, UFConstants.UF_UI_SEL_FEATURE_SHEET_BODY)}
        Do
            Dim selected As TaggedObject() = Nothing
            Dim name As String = FileNameFor(prefix, groups.Count + 1)
            Dim response As Selection.Response = UI.GetUI().SelectionManager.SelectTaggedObjects(
                "Select all components or bodies for this file, then click OK.", name,
                Selection.SelectionScope.AnyInAssembly, Selection.SelectionAction.ClearAndEnableSpecific,
                False, False, masks, selected)
            If response = Selection.Response.Ok AndAlso selected IsNot Nothing Then
                Dim group As New List(Of NXObject)()
                For Each item As TaggedObject In selected
                    If TypeOf item Is Component OrElse TypeOf item Is Body Then group.Add(DirectCast(item, NXObject))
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
        Dim writer As StepCreator = session.DexManager.CreateStepCreator()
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
            writer.ObjectTypes.Curves = False
            writer.ExportSelectionBlock.SelectionScope = ObjectSelector.Scope.SelectedObjects
            Dim bodies As New List(Of NXObject)()
            For Each picked As NXObject In group
                If TypeOf picked Is Component Then
                    Dim countBefore As Integer = bodies.Count
                    CollectOccurrenceBodies(DirectCast(picked, Component), bodies)
                    If bodies.Count = countBefore Then Throw New InvalidOperationException("No solid or sheet bodies found in " & DirectCast(picked, Component).DisplayName)
                Else
                    bodies.Add(picked)
                End If
            Next
            ' A component and one of its bodies may both be selected for the same file.
            Dim included As New Dictionary(Of Tag, Boolean)()
            For Each body As NXObject In bodies
                If included.ContainsKey(body.Tag) Then Continue For
                If Not writer.ExportSelectionBlock.SelectionComp.Add(body) Then
                    Throw New InvalidOperationException("NX could not add a selected body to the STEP export.")
                End If
                included.Add(body.Tag, True)
            Next
            writer.ProcessHoldFlag = True
            writer.Commit()
        Finally
            writer.Destroy()
        End Try
        ' AP214 precise solid and sheet exports contain faces, even when the body has open boundaries.
        For Each line As String In File.ReadLines(output)
            If line.IndexOf("ADVANCED_FACE(", StringComparison.OrdinalIgnoreCase) >= 0 Then Return
        Next
        Throw New IOException("NX produced a STEP file without body faces. Check that the selection contains loaded solid or sheet geometry.")
    End Sub

    Private Sub CollectOccurrenceBodies(component As Component, bodies As List(Of NXObject))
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
            If objectType = UFConstants.UF_solid_type AndAlso subtype = UFConstants.UF_solid_body_subtype Then
                bodies.Add(DirectCast(NXOpen.Utilities.NXObjectManager.Get(member), Body))
            End If
        Loop
        For Each child As Component In component.GetChildren()
            CollectOccurrenceBodies(child, bodies)
        Next
    End Sub

    Public Function GetUnloadOption(dummy As String) As Integer
        Return CInt(Session.LibraryUnloadOption.Immediately)
    End Function
End Module
