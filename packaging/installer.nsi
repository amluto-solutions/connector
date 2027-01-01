; Amluto Connector installer: for one user, without an administrator. build.ps1 gives the values.
; /DVERSION /DAPP (folder with the app) /DLISTS (folder with the made file lists) /DOUT
Unicode true
!include MUI2.nsh
!include nsDialogs.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include FileFunc.nsh

!ifdef TEST_NAME   ; only for tests/setup-check.ps1, next to an installed app
  !define NAME "${TEST_NAME}"
  !define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AmlutoConnectorTest"
!else
  !define NAME "Amluto Connector"
  !define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AmlutoConnector"
!endif
!define EXE "AmlutoConnector.exe"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define APPROVED "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

Name "${NAME}"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\Amluto Connector"
InstallDirRegKey HKCU "${UNKEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true
ManifestSupportedOS all
BrandingText "Amluto Solutions Ltd"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "CompanyName" "Amluto Solutions Ltd"
VIAddVersionKey "LegalCopyright" "© 2026 Amluto Solutions Ltd. MIT licence."
VIAddVersionKey "FileDescription" "${NAME} setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"

!define MUI_ICON "..\assets\icon\app.ico"
!define MUI_UNICON "..\assets\icon\app.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "${NAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "$(WELCOME)$\r$\n$\r$\n$(ONLY_YOU)$\r$\n$\r$\n$(TRADEMARK)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_DIRECTORY
Page custom OptionsShow OptionsLeave
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "$(OPEN_APP)"
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
UninstPage custom un.DataShow un.DataLeave
!insertmacro MUI_UNPAGE_INSTFILES
!ifndef OVPN_VERSION
  !define OVPN_VERSION ""
!endif
; Setup speaks the language of Windows; English if NSIS has no such language.
!include "languages\languages.nsh"
!macro FindLanguage
  ; NSIS knows only the old numbers of these languages.
  System::Call 'kernel32::GetUserDefaultUILanguage() i .r0'
  ${Select} $0
    ${Case2} 9242 11290   ; Serbian, Latin letters: Serbia, Montenegro
      StrCpy $LANGUAGE ${LANG_SERBIANLATIN}
    ${Case2} 10266 12314   ; Serbian, Cyrillic letters
      StrCpy $LANGUAGE ${LANG_SERBIAN}
    ${Case2} 3076 5124   ; Chinese: Hong Kong, Macau
      StrCpy $LANGUAGE ${LANG_TRADCHINESE}
  ${EndSelect}
  !ifdef TEST_LANGUAGE   ; only for pictures of the pages
    StrCpy $LANGUAGE ${LANG_${TEST_LANGUAGE}}
  !endif
!macroend

Var StopGui      ; 1: OpenVPN GUI must not start with Windows
Var HasGui       ; 1: it starts with Windows now
Var Box1
Var Box2
Var DeleteData

!macro CloseApp
  ; Only a copy that was installed knows this command. It disconnects the VPN and closes the app.
  ${If} ${FileExists} "$INSTDIR\${EXE}"
    DetailPrint "$(CLOSING)"
    ExecWait '"$INSTDIR\${EXE}" --quit'
    ; Windows keeps the file for a moment after the app ends.
    StrCpy $1 0
    ${Do}
      ClearErrors
      FileOpen $0 "$INSTDIR\${EXE}" a
      ${IfNot} ${Errors}
        FileClose $0
        ${ExitDo}
      ${EndIf}
      Sleep 500
      IntOp $1 $1 + 1
    ${LoopUntil} $1 >= 20
    ${If} $1 >= 20
      MessageBox MB_OK|MB_ICONEXCLAMATION "$(STILL_OPEN)" /SD IDOK
      SetErrorLevel 5
      Abort
    ${EndIf}
  ${EndIf}
!macroend

Function .onInit
  !insertmacro FindLanguage
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin11}
    MessageBox MB_OK|MB_ICONSTOP "$(NEEDS_11)" /SD IDOK
    SetErrorLevel 3
    Abort
  ${EndIf}
  SetRegView 64

  ; Does OpenVPN GUI start with Windows? The first byte of StartupApproved is odd when the user turned it off.
  StrCpy $HasGui 0
  ReadRegStr $0 HKCU "${RUNKEY}" "OPENVPN-GUI"
  ${If} $0 != ""
    StrCpy $HasGui 1
    ClearErrors
    System::Call 'advapi32::RegGetValueW(p 0x80000001, w "${APPROVED}", w "OPENVPN-GUI", i 0xFFFF, p 0, @r2, *i 1024 r3) i.r4'
    ${If} $4 = 0
    ${AndIf} $3 > 0
      System::Call '*$2(&i1 .r5)'
      IntOp $5 $5 & 1
      ${If} $5 = 1
        StrCpy $HasGui 0
      ${EndIf}
    ${EndIf}
  ${EndIf}

  ; A silent installation changes nothing outside the app, unless the command asks for it.
  StrCpy $StopGui 0
  ${GetParameters} $0
  ${IfNot} ${Silent}
    StrCpy $StopGui 1
  ${EndIf}
  ClearErrors
  ${GetOptions} $0 "/STOPGUI" $1
  ${IfNot} ${Errors}
    StrCpy $StopGui 1
  ${EndIf}
FunctionEnd

Function OptionsShow
  !ifdef TEST_LANGUAGE
    StrCpy $HasGui 1
  !endif
  ${If} $HasGui = 0
    Abort   ; nothing to ask
  ${EndIf}
  !insertmacro MUI_HEADER_TEXT "$(OPTIONS)" "$(OPTIONS_LINE)"
  nsDialogs::Create 1018
  Pop $1
  ${NSD_CreateCheckbox} 0 0u 100% 12u "$(STOP_GUI)"
  Pop $Box2
  ${NSD_SetState} $Box2 $StopGui
  ${NSD_CreateLabel} 12u 14u 95% 48u "$(STOP_GUI_LINE)"
  Pop $1
  nsDialogs::Show
FunctionEnd

Function OptionsLeave
  ${NSD_GetState} $Box2 $StopGui
FunctionEnd

Section "App"
  SetRegView 64
  !insertmacro CloseApp
  !include "${LISTS}\install.nsh"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}"

  WriteRegStr HKCU "${UNKEY}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${UNKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNKEY}" "Publisher" "Amluto Solutions Ltd"
  WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKCU "${UNKEY}" "URLInfoAbout" "https://connector.amluto.com/"
  WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNKEY}" "EstimatedSize" $0

  ; A start entry of another copy, such as the portable one, now starts the installed app.
  ReadRegStr $0 HKCU "${RUNKEY}" "AmlutoConnector"
  ${If} $0 != ""
    WriteRegStr HKCU "${RUNKEY}" "AmlutoConnector" '"$INSTDIR\${EXE}" --hidden'
  ${EndIf}

  ; A copy from another folder can still run. Then the installed app would only open the window of that copy.
  ExecWait '"$INSTDIR\${EXE}" --quit' $0
  ${If} $0 = 1
    MessageBox MB_OK|MB_ICONEXCLAMATION "$(STILL_OPEN)" /SD IDOK
  ${EndIf}

  ; The same switch as in Windows Settings > Apps > Startup. The entry itself stays.
  ${If} $StopGui = 1
  ${AndIf} $HasGui = 1
    WriteRegBin HKCU "${APPROVED}" "OPENVPN-GUI" 030000000000000000000000
  ${EndIf}
SectionEnd

Function un.onInit
  !insertmacro FindLanguage
  SetRegView 64
  StrCpy $DeleteData 0
FunctionEnd

Function un.DataShow
  !insertmacro MUI_HEADER_TEXT "$(DATA)" "$(DATA_LINE)"
  nsDialogs::Create 1018
  Pop $1
  ${NSD_CreateCheckbox} 0 0u 100% 12u "$(DELETE_DATA)"
  Pop $Box1
  ${NSD_CreateLabel} 12u 14u 95% 32u "$(DELETE_DATA_LINE)"
  Pop $1
  nsDialogs::Show
FunctionEnd

Function un.DataLeave
  ${NSD_GetState} $Box1 $DeleteData
FunctionEnd

Section "Uninstall"
  !insertmacro CloseApp
  !include "${LISTS}\remove.nsh"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  ; Another copy, such as the portable one, can own the start entry.
  ReadRegStr $0 HKCU "${RUNKEY}" "AmlutoConnector"
  ${If} $0 == '"$INSTDIR\${EXE}" --hidden'
    DeleteRegValue HKCU "${RUNKEY}" "AmlutoConnector"
    DeleteRegValue HKCU "${APPROVED}" "AmlutoConnector"
  ${EndIf}
  DeleteRegKey HKCU "${UNKEY}"
  ${If} $DeleteData = 1
    Delete "$LOCALAPPDATA\AmlutoConnector\*.json"
    Delete "$LOCALAPPDATA\AmlutoConnector\*.json.new"
    Delete "$LOCALAPPDATA\AmlutoConnector\logs\*.log"
    Delete "$LOCALAPPDATA\AmlutoConnector\run\*.ovpn"
    ; Folders that a stopped import left. The app makes them, and only for the time of an import.
    FindFirst $0 $1 "$LOCALAPPDATA\AmlutoConnector\import-*"
    ${DoWhile} $1 != ""
      RMDir /r "$LOCALAPPDATA\AmlutoConnector\$1"
      FindNext $0 $1
    ${Loop}
    FindClose $0
    RMDir "$LOCALAPPDATA\AmlutoConnector\logs"
    RMDir "$LOCALAPPDATA\AmlutoConnector\run"
    RMDir "$LOCALAPPDATA\AmlutoConnector"
  ${EndIf}
SectionEnd
