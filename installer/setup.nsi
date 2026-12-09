; Johnny Bravo IAS Viewer — installer (Windows Server 2012 … 2025, Windows 8.1 … 11; x64, ARM64, x86)
Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"

!define APP      "Johnny Bravo IAS Viewer"
!define EXE      "JohnnyBravo-IASViewer.exe"
!define VERSION  "1.0.1"
!define UNKEY    "Software\Microsoft\Windows\CurrentVersion\Uninstall\JohnnyBravoIASViewer"

Name "${APP}"
OutFile "..\out\JohnnyBravo-IASViewer-Setup-${VERSION}.exe"
InstallDir "$PROGRAMFILES\Johnny Bravo IAS Viewer"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "${APP} ${VERSION}"
VIProductVersion "1.0.1.0"
VIAddVersionKey /LANG=1033 "ProductName" "${APP}"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "FileDescription" "${APP} Setup"
VIAddVersionKey /LANG=1033 "LegalCopyright" "John Verburg"

!define MUI_ICON "..\assets\app.ico"
!define MUI_UNICON "..\assets\app.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Dutch"
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "German"

LangString NoNet ${LANG_DUTCH}   "Dit programma heeft .NET Framework 4.5 of nieuwer nodig (Windows Server 2012 en nieuwer hebben dat al).$\r$\n$\r$\nToch doorgaan?"
LangString NoNet ${LANG_ENGLISH} "This program needs .NET Framework 4.5 or newer (built in from Windows Server 2012).$\r$\n$\r$\nContinue anyway?"
LangString NoNet ${LANG_GERMAN}  "Dieses Programm benötigt .NET Framework 4.5 oder neuer (ab Windows Server 2012 enthalten).$\r$\n$\r$\nTrotzdem fortfahren?"
LangString SecApp ${LANG_DUTCH}   "Programma"
LangString SecApp ${LANG_ENGLISH} "Program"
LangString SecApp ${LANG_GERMAN}  "Programm"
LangString SecDesk ${LANG_DUTCH}   "Snelkoppeling op bureaublad"
LangString SecDesk ${LANG_ENGLISH} "Desktop shortcut"
LangString SecDesk ${LANG_GERMAN}  "Desktopverknüpfung"

Function .onInit
  !insertmacro MUI_LANGDLL_DISPLAY
  ${If} ${RunningX64}
    SetRegView 64
    StrCpy $INSTDIR "$PROGRAMFILES64\Johnny Bravo IAS Viewer"
  ${EndIf}
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 378389
    IfSilent +2
    MessageBox MB_YESNO|MB_ICONEXCLAMATION "$(NoNet)" IDYES +2
    Abort
  ${EndIf}
FunctionEnd

Function un.onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
FunctionEnd

Section "$(SecApp)" SEC_APP
  SectionIn RO
  SetShellVarContext all
  ; 1.0.0 was called "stack42 IAS Viewer": remove its shortcuts and uninstall entry. Its exe is replaced by
  ; this version for one start, because the 1.0.0 updater restarts that path; it then hands over and removes the folder.
  ${If} ${FileExists} "$PROGRAMFILES64\stack42 IAS Viewer\stack42-IASViewer.exe"
    StrCpy $0 "$PROGRAMFILES64\stack42 IAS Viewer"
  ${ElseIf} ${FileExists} "$PROGRAMFILES\stack42 IAS Viewer\stack42-IASViewer.exe"
    StrCpy $0 "$PROGRAMFILES\stack42 IAS Viewer"
  ${Else}
    StrCpy $0 ""
  ${EndIf}
  ${If} $0 != ""
    Delete "$0\uninstall.exe"
    Delete "$0\README.md"
    SetOutPath "$0"
    File /oname=stack42-IASViewer.exe "..\out\${EXE}"
    Delete "$SMPROGRAMS\stack42 IAS Viewer\*.lnk"
    RMDir "$SMPROGRAMS\stack42 IAS Viewer"
    Delete "$DESKTOP\stack42 IAS Viewer.lnk"
    DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\stack42IASViewer"
  ${EndIf}
  SetOutPath "$INSTDIR"
  File "..\out\${EXE}"
  File "..\README.md"
  CreateDirectory "$SMPROGRAMS\${APP}"
  CreateShortcut "$SMPROGRAMS\${APP}\${APP}.lnk" "$INSTDIR\${EXE}"
  CreateShortcut "$SMPROGRAMS\${APP}\${APP} (demo).lnk" "$INSTDIR\${EXE}" "--demo"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  WriteRegStr HKLM "${UNKEY}" "DisplayName" "${APP}"
  WriteRegStr HKLM "${UNKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNKEY}" "Publisher" "John Verburg"
  WriteRegStr HKLM "${UNKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKLM "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNKEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKLM "${UNKEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKLM "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNKEY}" "NoRepair" 1
  WriteRegDWORD HKLM "${UNKEY}" "EstimatedSize" 400
SectionEnd

Section "$(SecDesk)" SEC_DESK
  SetShellVarContext all
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${EXE}"
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APP}\*.lnk"
  RMDir "$SMPROGRAMS\${APP}"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegKey HKLM "${UNKEY}"
SectionEnd
