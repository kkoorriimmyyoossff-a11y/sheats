Attribute VB_Name = "ExportPDFModule"
Option Explicit

Public Sub ExportAllToPDF()
    Dim wb As Workbook
    Dim wsNames() As String
    Dim i As Long, countSheets As Long
    Dim pdfPath As String
    Dim pdfFileName As String
    Dim msgTitle As String
    Dim okMsg As String
    Dim errMsg As String
    Dim noPathMsg As String
    Dim prevScreenUpdating As Boolean
    Dim prevDisplayAlerts As Boolean

    Set wb = ThisWorkbook
    msgTitle = ChrW(1578) & ChrW(1589) & ChrW(1583) & ChrW(1610) & ChrW(1585) & " PDF"

    If wb.Path = "" Then
        noPathMsg = ChrW(1605) & ChrW(1606) & " " & ChrW(1601) & ChrW(1590) & ChrW(1604) & ChrW(1603) & " " & _
                    ChrW(1575) & ChrW(1581) & ChrW(1601) & ChrW(1592) & " " & ChrW(1605) & ChrW(1604) & ChrW(1601) & " " & _
                    ChrW(1575) & ChrW(1604) & ChrW(1573) & ChrW(1603) & ChrW(1587) & ChrW(1610) & ChrW(1604) & " " & _
                    ChrW(1571) & ChrW(1608) & ChrW(1604) & ChrW(1575) & ChrW(1611) & " " & ChrW(1579) & ChrW(1605) & " " & _
                    ChrW(1571) & ChrW(1593) & ChrW(1583) & " " & ChrW(1575) & ChrW(1604) & ChrW(1605) & ChrW(1581) & _
                    ChrW(1575) & ChrW(1608) & ChrW(1604) & ChrW(1577) & "."
        MsgBox noPathMsg, vbExclamation, msgTitle
        Exit Sub
    End If

    If wb.Worksheets.Count < 2 Then
        Exit Sub
    End If

    pdfFileName = ChrW(1575) & ChrW(1604) & ChrW(1605) & ChrW(1578) & ChrW(1608) & ChrW(1587) & ChrW(1591) & ChrW(1575) & ChrW(1578) & ".pdf"
    pdfPath = wb.Path & Application.PathSeparator & pdfFileName

    countSheets = 0
    ReDim wsNames(0 To wb.Worksheets.Count - 2)
    ' Export sheets 2..N (skip index sheet #1) => 68 A4 Portrait pages
    For i = 2 To wb.Worksheets.Count
        wsNames(countSheets) = wb.Worksheets(i).Name
        countSheets = countSheets + 1
    Next i

    prevScreenUpdating = Application.ScreenUpdating
    prevDisplayAlerts = Application.DisplayAlerts

    On Error GoTo ErrHandler
    Application.ScreenUpdating = False
    Application.DisplayAlerts = False

    wb.Worksheets(wsNames).Select
    ActiveSheet.ExportAsFixedFormat _
        Type:=xlTypePDF, _
        Filename:=pdfPath, _
        Quality:=xlQualityStandard, _
        IncludeDocProperties:=True, _
        IgnorePrintAreas:=False, _
        OpenAfterPublish:=True

    wb.Worksheets(1).Select
    Application.ScreenUpdating = prevScreenUpdating
    Application.DisplayAlerts = prevDisplayAlerts

    okMsg = ChrW(1578) & ChrW(1605) & " " & ChrW(1578) & ChrW(1589) & ChrW(1583) & ChrW(1610) & ChrW(1585) & " " & _
            ChrW(1605) & ChrW(1604) & ChrW(1601) & " PDF " & ChrW(1576) & ChrW(1606) & ChrW(1580) & ChrW(1575) & ChrW(1581) & ":"
    MsgBox okMsg & vbCrLf & pdfPath, vbInformation, msgTitle
    Exit Sub

ErrHandler:
    On Error Resume Next
    wb.Worksheets(1).Select
    Application.ScreenUpdating = prevScreenUpdating
    Application.DisplayAlerts = prevDisplayAlerts
    errMsg = ChrW(1581) & ChrW(1583) & ChrW(1579) & " " & ChrW(1582) & ChrW(1591) & ChrW(1571) & " " & _
             ChrW(1571) & ChrW(1579) & ChrW(1606) & ChrW(1575) & ChrW(1569) & " " & ChrW(1578) & ChrW(1589) & _
             ChrW(1583) & ChrW(1610) & ChrW(1585) & " PDF:"
    MsgBox errMsg & vbCrLf & Err.Description, vbCritical, msgTitle
End Sub
