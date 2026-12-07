#ifndef PosEdition
  #define PosEdition "Standard"
#endif
#ifndef AppSource
  #define AppSource "..\src\RestaurantPOS14\bin\Release"
#endif
#if PosEdition == "Online"
  #define MyAppName "RestaurantPOS14 Online"
  #define MyAppFolder "RestaurantPOS14 Online"
  #define MySettingsFolder "RestaurantPOS14.Online"
  #define MyAppGuid "2D3B9454-85F0-4DCA-8F19-8473F05E4CBA"
  #define OtherAppFolder "RestaurantPOS14"
  #define OtherAppGuid "CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4"
#else
  #define MyAppName "RestaurantPOS14 Standard"
  #define MyAppFolder "RestaurantPOS14"
  #define MySettingsFolder "RestaurantPOS14"
  #define MyAppGuid "CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4"
  #define OtherAppFolder "RestaurantPOS14 Online"
  #define OtherAppGuid "2D3B9454-85F0-4DCA-8F19-8473F05E4CBA"
#endif
#define MyAppVersion GetVersionNumbersString(AppSource + "\RestaurantPOS14.exe")
#define MyAppPublisher "Hitech Computers"
#define MyAppExeName "RestaurantPOS14.exe"
#define CrystalRuntimeVersion "13.0.24.2970"
#define VCRuntimeVersion "14.44.35211.0"

[Setup]
AppId={{{#MyAppGuid}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={commonpf32}\Hitech Computers\{#MyAppFolder}
DefaultGroupName=Hitech Computers\{#MyAppName}
DisableProgramGroupPage=yes
UsePreviousAppDir=no
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\output\installer
OutputBaseFilename=Hitech_RestaurantPOS14_{#PosEdition}_Setup_{#MyAppVersion}
SetupIconFile=..\src\RestaurantPOS14\app.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
MinVersion=6.1sp1
CloseApplications=yes
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no
SetupLogging=yes
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} installer
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoCopyright=Copyright (C) {#MyAppPublisher}
InfoAfterFile=CombinedInstallNotes.txt

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[InstallDelete]
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\{#MyAppExeName}"
Type: files; Name: "{app}\{#MyAppExeName}.config"
Type: files; Name: "{app}\AllReceiptRenderSmoke.*"
Type: files; Name: "{app}\InvoicePrintSmoke.*"
Type: files; Name: "{app}\ReportLayoutProbe.*"
Type: files; Name: "{app}\ButtonPaintProbe.*"
Type: files; Name: "{app}\ButtonLongTextProbe.*"
Type: files; Name: "{app}\SstReceiptRenderSmoke.*"
Type: filesandordirs; Name: "{app}\lib"

[Dirs]
Name: "{app}\Menu Items Image"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{app}\PDF Reports"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{app}\Secondary Display Images"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\{#MySettingsFolder}\InstallLogs"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\{#MySettingsFolder}\UpgradeBackups"; Flags: uninsneveruninstall

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.xml,*.ttf,LC.txt,*Smoke.*,*Probe.*,lib\*,Menu Items Image\*,PDF Reports\*,Secondary Display Images\*,OnlineOrderingRuntime\*"; Flags: ignoreversion recursesubdirs createallsubdirs
#if PosEdition == "Online"
Source: "{#AppSource}\OnlineOrderingRuntime\*"; DestDir: "{app}\OnlineOrderingRuntime"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
Source: "{#AppSource}\*.xml"; DestDir: "{app}"; Permissions: users-modify; Flags: ignoreversion
Source: "{#AppSource}\LC.txt"; DestDir: "{app}"; Permissions: users-modify; Flags: ignoreversion onlyifdoesntexist uninsneveruninstall
Source: "{#AppSource}\IDAutomationHC39M.ttf"; DestDir: "{autofonts}"; FontInstall: "IDAutomationHC39M"; Flags: onlyifdoesntexist uninsneveruninstall; Check: ShouldInstallBarcodeFont
Source: "{#AppSource}\Menu Items Image\*"; DestDir: "{app}\Menu Items Image"; Flags: ignoreversion onlyifdoesntexist recursesubdirs createallsubdirs uninsneveruninstall skipifsourcedoesntexist
Source: "{#AppSource}\Secondary Display Images\*"; DestDir: "{app}\Secondary Display Images"; Flags: ignoreversion onlyifdoesntexist recursesubdirs createallsubdirs uninsneveruninstall skipifsourcedoesntexist
Source: "prerequisites\NDP48-x86-x64-AllOS-ENU.exe"; Flags: dontcopy
Source: "prerequisites\CRRuntime_32bit_13_0_24.msi"; Flags: dontcopy
Source: "prerequisites\VC_redist.x86.exe"; Flags: dontcopy
Source: "prerequisites\SQLEXPRWT_x64_ENU.exe"; Flags: dontcopy
Source: "..\output\sql2008-win11-fix\Fix-SQL2008R2-Windows11.exe"; Flags: dontcopy
Source: "..\output\sql2008-win11-fix\SqlExpressBootstrap.exe"; Flags: dontcopy

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
#if PosEdition == "Online"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Hitech POS Online ordering"""; Flags: runhidden
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""Hitech POS Online ordering"" dir=in action=allow program=""{app}\OnlineOrderingRuntime\node.exe"" protocol=TCP profile=private enable=yes"; Flags: runhidden
#endif
Filename: "{app}\{#MyAppExeName}"; Description: "Launch RestaurantPOS14"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent; Check: CanLaunchApplication

[UninstallRun]
#if PosEdition == "Online"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Hitech POS Online ordering"""; Flags: runhidden; RunOnceId: "RemoveOnlineOrderingFirewallRule"
#endif

[Code]
const
  DotNet48Release = 528040;
  CrystalDisplayName = 'SAP Crystal Reports runtime engine for .NET Framework (32-bit)';
  CrystalRequiredVersion = '{#CrystalRuntimeVersion}';
  VCRuntimeRequiredVersion = '{#VCRuntimeVersion}';
  UninstallRoot = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\';
  LegacyUninstallKey = '{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}}_is1';
  CurrentUninstallKey = '{{#MyAppGuid}}_is1';
  OtherUninstallKey = '{{#OtherAppGuid}}_is1';

var
  PrerequisiteRestartRequired: Boolean;
  LegacyBackupDirectory: String;
  ProcessedUninstaller: String;
  RetainedLegacyDirectory: String;

#include "UpgradePolicy.iss"
#include "EditionPolicy.iss"

function ShouldInstallBarcodeFont: Boolean;
begin
  { Reuse a loaded font, including one registered from an older POS folder. }
  Result := not FontExists('IDAutomationHC39M');
end;

function IsSuccessfulInstallerExitCode(const ResultCode: Integer): Boolean;
begin
  Result := (ResultCode = 0) or (ResultCode = 1638) or
    (ResultCode = 1641) or (ResultCode = 3010);
end;

function IsRestartExitCode(const ResultCode: Integer): Boolean;
begin
  Result := (ResultCode = 1641) or (ResultCode = 3010);
end;

function ReadVersionPart(const Version: String; const PartIndex: Integer): Integer;
var
  I: Integer;
  CurrentPart: Integer;
  Digits: String;
begin
  Result := 0;
  CurrentPart := 0;
  Digits := '';

  for I := 1 to Length(Version) do
  begin
    if (Version[I] >= '0') and (Version[I] <= '9') then
      Digits := Digits + Version[I]
    else if Version[I] = '.' then
    begin
      if CurrentPart = PartIndex then
      begin
        Result := StrToIntDef(Digits, 0);
        exit;
      end;
      CurrentPart := CurrentPart + 1;
      Digits := '';
    end;
  end;

  if CurrentPart = PartIndex then
    Result := StrToIntDef(Digits, 0);
end;

function CompareVersions(const LeftVersion, RightVersion: String): Integer;
var
  I: Integer;
  LeftPart: Integer;
  RightPart: Integer;
begin
  Result := 0;
  for I := 0 to 3 do
  begin
    LeftPart := ReadVersionPart(LeftVersion, I);
    RightPart := ReadVersionPart(RightVersion, I);
    if LeftPart < RightPart then
    begin
      Result := -1;
      exit;
    end;
    if LeftPart > RightPart then
    begin
      Result := 1;
      exit;
    end;
  end;
end;

function IsDotNet48OrLaterInstalled: Boolean;
var
  ReleaseValue: Cardinal;
begin
  Result := False;
  if IsWin64 and RegQueryDWordValue(HKLM64,
    'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full',
    'Release', ReleaseValue) then
    Result := ReleaseValue >= DotNet48Release;

  if (not Result) and RegQueryDWordValue(HKLM32,
    'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full',
    'Release', ReleaseValue) then
    Result := ReleaseValue >= DotNet48Release;
end;

function IsRequiredVCRuntimeInstalled: Boolean;
var
  Installed: Cardinal;
  InstalledVersion: String;
begin
  Result := False;
  if RegQueryDWordValue(HKLM32,
    'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86',
    'Installed', Installed) and (Installed = 1) and
    RegQueryStringValue(HKLM32,
    'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86',
    'Version', InstalledVersion) then
    Result := CompareVersions(InstalledVersion, VCRuntimeRequiredVersion) >= 0;
end;

function IsRequiredCrystalRuntimeInstalled: Boolean;
var
  Subkeys: TArrayOfString;
  I: Integer;
  DisplayName: String;
  DisplayVersion: String;
  KeyName: String;
begin
  Result := False;
  if not RegGetSubkeyNames(HKLM32, UninstallRoot, Subkeys) then
    exit;

  for I := 0 to GetArrayLength(Subkeys) - 1 do
  begin
    KeyName := UninstallRoot + Subkeys[I];
    if RegQueryStringValue(HKLM32, KeyName, 'DisplayName', DisplayName) and
      (CompareText(DisplayName, CrystalDisplayName) = 0) and
      RegQueryStringValue(HKLM32, KeyName, 'DisplayVersion', DisplayVersion) and
      (CompareVersions(DisplayVersion, CrystalRequiredVersion) >= 0) then
    begin
      Result := True;
      exit;
    end;
  end;
end;


function CopyDirectoryTree(const SourceDirectory, DestinationDirectory: String): Boolean;
var
  FindRec: TFindRec;
  SourcePath: String;
  DestinationPath: String;
begin
  Result := True;
  if not DirExists(SourceDirectory) then
    exit;

  if not ForceDirectories(DestinationDirectory) then
  begin
    Result := False;
    exit;
  end;

  if FindFirst(AddBackslash(SourceDirectory) + '*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Name <> '.') and (FindRec.Name <> '..') then
        begin
          SourcePath := AddBackslash(SourceDirectory) + FindRec.Name;
          DestinationPath := AddBackslash(DestinationDirectory) + FindRec.Name;
          if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
          begin
            if not CopyDirectoryTree(SourcePath, DestinationPath) then
              Result := False;
          end
          else if not CopyFile(SourcePath, DestinationPath, False) then
            Result := False;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function BackupFileIfPresent(const SourcePath, DestinationName: String): Boolean;
begin
  Result := True;
  if FileExists(SourcePath) then
  begin
    if not ForceDirectories(LegacyBackupDirectory) then
      Result := False
    else
      Result := CopyFile(SourcePath,
        AddBackslash(LegacyBackupDirectory) + DestinationName, False);
  end;
end;

function BackupLegacyDataFrom(const InstallDirectory: String): Boolean;
begin
  Result := True;
  if not DirExists(InstallDirectory) then
    exit;

  Log('Backing up legacy user data from ' + InstallDirectory);
  Result := BackupFileIfPresent(AddBackslash(InstallDirectory) + 'LC.txt',
    'LC.txt') and Result;
  Result := BackupFileIfPresent(AddBackslash(InstallDirectory) + 'SQLSettings.dat',
    'SQLSettings.dat') and Result;
  Result := BackupFileIfPresent(AddBackslash(InstallDirectory) + 'EInvoiceConfig.json',
    'EInvoiceConfig.json') and Result;
  Result := BackupFileIfPresent(AddBackslash(InstallDirectory) +
    'RestaurantPOS14.exe.config', 'RestaurantPOS14.exe.config.legacy') and Result;
  Result := CopyDirectoryTree(AddBackslash(InstallDirectory) + 'Menu Items Image',
    AddBackslash(LegacyBackupDirectory) + 'Menu Items Image') and Result;
  Result := CopyDirectoryTree(AddBackslash(InstallDirectory) + 'PDF Reports',
    AddBackslash(LegacyBackupDirectory) + 'PDF Reports') and Result;
  Result := CopyDirectoryTree(AddBackslash(InstallDirectory) +
    'Secondary Display Images', AddBackslash(LegacyBackupDirectory) +
    'Secondary Display Images') and Result;
end;

function RestoreLegacyData: Boolean;
var
  AppDirectory: String;
begin
  Result := True;
  if (LegacyBackupDirectory = '') or
    (not DirExists(LegacyBackupDirectory)) then
    exit;

  AppDirectory := ExpandConstant('{app}');
  Log('Restoring preserved user data to ' + AppDirectory);
  if FileExists(AddBackslash(LegacyBackupDirectory) + 'LC.txt') then
    Result := CopyFile(AddBackslash(LegacyBackupDirectory) + 'LC.txt',
      AddBackslash(AppDirectory) + 'LC.txt', False) and Result;
  if FileExists(AddBackslash(LegacyBackupDirectory) + 'SQLSettings.dat') then
    Result := CopyFile(AddBackslash(LegacyBackupDirectory) + 'SQLSettings.dat',
      AddBackslash(AppDirectory) + 'SQLSettings.dat', False) and Result;
  if FileExists(AddBackslash(LegacyBackupDirectory) + 'EInvoiceConfig.json') then
    Result := CopyFile(AddBackslash(LegacyBackupDirectory) + 'EInvoiceConfig.json',
      AddBackslash(AppDirectory) + 'EInvoiceConfig.json', False) and Result;
  if FileExists(AddBackslash(LegacyBackupDirectory) +
    'RestaurantPOS14.exe.config.legacy') then
    Result := CopyFile(AddBackslash(LegacyBackupDirectory) +
      'RestaurantPOS14.exe.config.legacy', AddBackslash(AppDirectory) +
      'RestaurantPOS14.exe.config.legacy', False) and Result;
  Result := CopyDirectoryTree(AddBackslash(LegacyBackupDirectory) + 'Menu Items Image',
    AddBackslash(AppDirectory) + 'Menu Items Image') and Result;
  Result := CopyDirectoryTree(AddBackslash(LegacyBackupDirectory) + 'PDF Reports',
    AddBackslash(AppDirectory) + 'PDF Reports') and Result;
  Result := CopyDirectoryTree(AddBackslash(LegacyBackupDirectory) +
    'Secondary Display Images', AddBackslash(AppDirectory) +
    'Secondary Display Images') and Result;
end;

function RetainLegacyFolder(const Directory, Reason: String): String;
begin
  Result := '';
  if not BackupLegacyDataFrom(Directory) then
  begin
    Result := 'The previous POS files could not be backed up from ' + Directory + '. No old files have been removed.';
    exit;
  end;
  if not SaveStringToFile(AddBackslash(LegacyBackupDirectory) + 'retained-legacy-installations.txt',
    Reason + #13#10 + 'Old folder retained: ' + Directory + #13#10, True) then
  begin
    Result := 'Setup could not record the retained legacy files. No old files have been removed.';
    exit;
  end;
  RetainedLegacyDirectory := Directory;
  Log(Reason + '; previous files retained at ' + Directory);
end;

function RunLegacyUninstaller(const RootKey: Integer;
  const KeyName: String): String;
var
  CommandLine: String;
  FileName: String;
  Parameters: String;
  InstallLocation: String;
  ResultCode: Integer;
begin
  Result := '';
  if RegQueryStringValue(RootKey, UninstallRoot + KeyName,
    'InstallLocation', InstallLocation) then
  begin
    if not BackupLegacyDataFrom(RemoveBackslashUnlessRoot(InstallLocation)) then
    begin
      Result := 'The existing RestaurantPOS14 data could not be backed up. ' +
        'Setup stopped before uninstalling the old version.';
      exit;
    end;
  end;

  if not RegQueryStringValue(RootKey, UninstallRoot + KeyName,
    'QuietUninstallString', CommandLine) then
    RegQueryStringValue(RootKey, UninstallRoot + KeyName,
      'UninstallString', CommandLine);

  SplitCommandLine(CommandLine, FileName, Parameters);
  InstallLocation := CleanInstallDirectory(InstallLocation);
  if InstallLocation = '' then InstallLocation := ExtractFileDir(FileName);
  if IsInPlaceUpgrade(KeyName, InstallLocation, FileName, ExpandConstant('{app}')) then
  begin
    Log('Updating the current installation in place; its uninstaller will not be run.');
    exit;
  end;
  if CanRetainLegacyFont(KeyName, InstallLocation) then
  begin
    { A registered legacy font can remain locked even with every POS process closed. }
    Result := RetainLegacyFolder(InstallLocation, 'Barcode font retained; old uninstaller not invoked');
    exit;
  end;
  if CommandLine = '' then exit;
  if (FileName = '') or (CompareText(FileName, ProcessedUninstaller) = 0) then
  begin
    if FileName = '' then
      Result := 'The previous POS uninstall command is not a valid Inno uninstaller path. ' +
        'The old files have been kept. See the setup log for diagnosis.';
    exit;
  end;

  if not BackupLegacyDataFrom(InstallLocation) then
  begin
    Result := 'The previous POS files could not be backed up from ' + InstallLocation + '. Setup stopped without removing them.';
    exit;
  end;
  if not ResolveUninstallerFile(InstallLocation, FileName) then
  begin
    if CanRetainMissingLegacy(KeyName, InstallLocation, FileName, ExpandConstant('{app}')) then
    begin
      Result := RetainLegacyFolder(InstallLocation, 'Missing uninstaller: ' + FileName);
      exit;
    end;
    Result := 'The previous POS uninstaller could not be found: ' + FileName + '. ' +
      'The old files have been kept. Check the previous application folder and setup log.';
    exit;
  end;

  if not SameInstallDirectory(InstallLocation, ExtractFileDir(FileName)) then
    if not BackupLegacyDataFrom(ExtractFileDir(FileName)) then
    begin
      Result := 'The resolved previous POS folder could not be backed up. No old files have been removed.';
      exit;
    end;

  if Pos('/VERYSILENT', Uppercase(Parameters)) = 0 then
    Parameters := Parameters + ' /VERYSILENT';
  if Pos('/SUPPRESSMSGBOXES', Uppercase(Parameters)) = 0 then
    Parameters := Parameters + ' /SUPPRESSMSGBOXES';
  if Pos('/NORESTART', Uppercase(Parameters)) = 0 then
    Parameters := Parameters + ' /NORESTART';

  Parameters := Parameters + ' /LOG="' + ExpandConstant('{commonappdata}\RestaurantPOS14\InstallLogs\legacy_uninstall.log') + '"';
  Log('Removing previous RestaurantPOS14 version with ' + FileName);
  if not Exec(FileName, Trim(Parameters), '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode) then
  begin
    Log('Uninstaller launch failed: ' + FileName + '; Windows error ' + IntToStr(ResultCode) + ': ' + SysErrorMessage(ResultCode));
    Result := 'Windows could not start the previous POS uninstaller: ' + FileName + #13#10 +
      'Windows error ' + IntToStr(ResultCode) + ': ' + SysErrorMessage(ResultCode) + #13#10 +
      'The old files have been kept. See the setup log for this exact Windows error.';
    exit;
  end;

  if not IsSuccessfulInstallerExitCode(ResultCode) then
  begin
    Result := 'The previous RestaurantPOS14 version could not be removed ' +
      '(exit code ' + IntToStr(ResultCode) + '). Close RestaurantPOS14.exe in Task Manager > Details, ' +
      'or restart Windows and run setup before opening the POS. See ' +
      ExpandConstant('{commonappdata}\RestaurantPOS14\InstallLogs\legacy_uninstall.log') + '.';
    exit;
  end;

  ProcessedUninstaller := FileName;
  if IsRestartExitCode(ResultCode) then
    PrerequisiteRestartRequired := True;
end;

function InstallPrerequisite(const FileName, Parameters,
  FriendlyName: String): String;
var
  ResultCode: Integer;
begin
  Result := '';
  Log('Installing prerequisite: ' + FriendlyName);
  if not Exec(ExpandConstant('{tmp}\' + FileName), Parameters, '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode) then
  begin
    Result := 'Windows could not start the ' + FriendlyName + ' installer.';
    exit;
  end;

  if not IsSuccessfulInstallerExitCode(ResultCode) then
  begin
    Result := FriendlyName + ' could not be installed (exit code ' +
      IntToStr(ResultCode) + '). See ' +
      ExpandConstant('{commonappdata}\RestaurantPOS14\InstallLogs') +
      ' for the prerequisite log.';
    exit;
  end;

  if IsRestartExitCode(ResultCode) then
    PrerequisiteRestartRequired := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  LegacyDirectory: String;
  ErrorMessage: String;
  LogDirectory: String;
  ResultCode: Integer;
begin
  Result := '';
#if PosEdition == "Online"
  if EditionDirectoriesOverlap(ExpandConstant('{app}'), ExpandConstant('{commonpf32}\Hitech Computers\RestaurantPOS14')) or
    EditionDirectoriesOverlap(ExpandConstant('{app}'), ExpandConstant('{commonpf32}\Hi Tech Computers\Rest Touch\RestaurantPOS14')) then
#else
  if EditionDirectoriesOverlap(ExpandConstant('{app}'), ExpandConstant('{commonpf32}\Hitech Computers\RestaurantPOS14 Online')) then
#endif
  begin
    Result := 'The Standard and Online editions must use separate installation folders.';
    exit;
  end;
  if RegQueryStringValue(HKLM32, UninstallRoot + OtherUninstallKey, 'InstallLocation', LegacyDirectory) then
    if EditionDirectoriesOverlap(LegacyDirectory, ExpandConstant('{app}')) then
    begin
      Result := 'The other edition is installed in this folder. Choose a separate folder.';
      exit;
    end;
  if RegQueryStringValue(HKCU, UninstallRoot + OtherUninstallKey, 'InstallLocation', LegacyDirectory) then
    if EditionDirectoriesOverlap(LegacyDirectory, ExpandConstant('{app}')) then
  begin
    Result := 'The other edition is installed in this folder. Choose a separate folder.';
    exit;
  end;
  LegacyBackupDirectory := ExpandConstant('{commonappdata}\{#MySettingsFolder}\UpgradeBackups\') +
    GetDateTimeString('yyyymmdd-hhnnss', '-', ':') + '-{#MyAppVersion}';
  LogDirectory := ExpandConstant('{commonappdata}\{#MySettingsFolder}\InstallLogs');
  ForceDirectories(LegacyBackupDirectory);
  ForceDirectories(LogDirectory);

#if PosEdition == "Standard"
  LegacyDirectory := ExpandConstant('{commonpf32}\Hi Tech Computers\Rest Touch\RestaurantPOS14');
  if not BackupLegacyDataFrom(LegacyDirectory) then
  begin
    Result := 'The legacy RestaurantPOS14 data could not be backed up.';
    exit;
  end;
#else
  LegacyDirectory := '';
#endif
  if not BackupLegacyDataFrom(ExpandConstant('{app}')) then
  begin
    Result := 'The current RestaurantPOS14 data could not be backed up.';
    exit;
  end;

  if not IsDotNet48OrLaterInstalled then
  begin
    ExtractTemporaryFile('NDP48-x86-x64-AllOS-ENU.exe');
    ErrorMessage := InstallPrerequisite('NDP48-x86-x64-AllOS-ENU.exe',
      '/q /norestart /log "' + AddBackslash(LogDirectory) + 'dotnet48.log"',
      'Microsoft .NET Framework 4.8');
    if ErrorMessage <> '' then
    begin
      Result := ErrorMessage;
      exit;
    end;
  end;

  if PrerequisiteRestartRequired then
  begin
    NeedsRestart := True;
    Result := 'Windows needs a restart to finish .NET installation. Restart and run this setup again. Your existing app and database are preserved.';
    exit;
  end;

  if not IsRequiredVCRuntimeInstalled then
  begin
    ExtractTemporaryFile('VC_redist.x86.exe');
    ErrorMessage := InstallPrerequisite('VC_redist.x86.exe',
      '/install /quiet /norestart /log "' + AddBackslash(LogDirectory) +
      'vc_redist_x86.log"', 'Microsoft Visual C++ 2015-2022 Runtime (x86)');
    if ErrorMessage <> '' then
    begin
      Result := ErrorMessage;
      exit;
    end;
  end;

  if not IsRequiredCrystalRuntimeInstalled then
  begin
    ExtractTemporaryFile('CRRuntime_32bit_13_0_24.msi');
    Log('Installing prerequisite: SAP Crystal Reports Runtime 13.0.24 (x86)');
    if not Exec(ExpandConstant('{sys}\msiexec.exe'),
      '/i "' + ExpandConstant('{tmp}\CRRuntime_32bit_13_0_24.msi') +
      '" /qn /norestart /L*v "' + AddBackslash(LogDirectory) +
      'crystal_runtime_x86.log"', '', SW_HIDE, ewWaitUntilTerminated,
      ResultCode) then
      ErrorMessage := 'Windows could not start the SAP Crystal Reports Runtime installer.'
    else if not IsSuccessfulInstallerExitCode(ResultCode) then
    begin
      ErrorMessage := 'SAP Crystal Reports Runtime 13.0.24 (x86) could not ' +
        'be installed (exit code ' + IntToStr(ResultCode) + '). See ' +
        AddBackslash(LogDirectory) + 'crystal_runtime_x86.log.';
    end
    else if IsRestartExitCode(ResultCode) then
    begin
      PrerequisiteRestartRequired := True;
    end;
    if ErrorMessage <> '' then
    begin
      Result := ErrorMessage;
      exit;
    end;
  end;

  if PrerequisiteRestartRequired then
  begin
    NeedsRestart := True;
    Result := 'Windows must restart to finish installing prerequisites. Restart and run this setup again. Your current app and database have not been removed.';
    exit;
  end;

  if IsWin64 then
  begin
    WizardForm.PreparingLabel.Caption := 'Preparing database components. Existing databases will be preserved.';
    ExtractTemporaryFile('SqlExpressBootstrap.exe');
    ExtractTemporaryFile('Fix-SQL2008R2-Windows11.exe');
    ExtractTemporaryFile('SQLEXPRWT_x64_ENU.exe');
    if not Exec(ExpandConstant('{tmp}\\SqlExpressBootstrap.exe'),
      '--ensure "' + ExpandConstant('{tmp}\\SQLEXPRWT_x64_ENU.exe') +
      '" "' + ExpandConstant('{tmp}\\Fix-SQL2008R2-Windows11.exe') +
      '" "' + ExpandConstant('{app}') +
      '" "' + LegacyDirectory +
      '" "' + AddBackslash(LogDirectory) + 'sql_bootstrap.log"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      Result := 'Windows could not prepare SQL Server. Your existing app and databases have been preserved.';
      exit;
    end;
    if ResultCode = 3010 then
    begin
      PrerequisiteRestartRequired := True;
      NeedsRestart := True;
      Result := 'Windows needs a restart before database preparation can finish. Restart and run this setup again. Existing databases are preserved.';
      exit;
    end;
    if ResultCode <> 0 then
    begin
      Result := 'Database preparation failed (exit code ' + IntToStr(ResultCode) +
        '). Your existing app and databases have been preserved. See ' +
        AddBackslash(LogDirectory) + 'sql_bootstrap.log and the SQL setup summary.';
      exit;
    end;
  end;

  NeedsRestart := PrerequisiteRestartRequired;
end;

procedure RegisterCloseResources(const Directory: String);
var
  FindRec: TFindRec;
begin
  if not DirExists(Directory) then exit;
  RegisterExtraCloseApplicationsResource(False, AddBackslash(Directory) + '{#MyAppExeName}');
  if FindFirst(AddBackslash(Directory) + '*.dll', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
          RegisterExtraCloseApplicationsResource(False, AddBackslash(Directory) + FindRec.Name);
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

procedure RegisterRegisteredInstall(const RootKey: Integer; const KeyName: String);
var
  Directory: String;
begin
  if RegQueryStringValue(RootKey, UninstallRoot + KeyName, 'InstallLocation', Directory) then
    RegisterCloseResources(RemoveBackslashUnlessRoot(Directory));
end;

procedure RegisterExtraCloseApplicationsResources;
begin
  RegisterCloseResources(ExpandConstant('{app}'));
#if PosEdition == "Standard"
  RegisterCloseResources(ExpandConstant('{commonpf32}\Hi Tech Computers\Rest Touch\RestaurantPOS14'));
  RegisterRegisteredInstall(HKLM32, LegacyUninstallKey);
  RegisterRegisteredInstall(HKCU, LegacyUninstallKey);
#endif
  RegisterRegisteredInstall(HKLM32, CurrentUninstallKey);
  RegisterRegisteredInstall(HKCU, CurrentUninstallKey);
end;

function IsThisEditionProcess(const ProcessPath: String): Boolean;
var
  Directory, RegisteredDirectory: String;
begin
  Directory := ExtractFileDir(ProcessPath);
  Result := SameInstallDirectory(Directory, ExpandConstant('{app}'));
  if RegQueryStringValue(HKLM32, UninstallRoot + CurrentUninstallKey, 'InstallLocation', RegisteredDirectory) then
    Result := Result or SameInstallDirectory(Directory, RegisteredDirectory);
  if RegQueryStringValue(HKCU, UninstallRoot + CurrentUninstallKey, 'InstallLocation', RegisteredDirectory) then
    Result := Result or SameInstallDirectory(Directory, RegisteredDirectory);
#if PosEdition == "Standard"
  Result := Result or SameInstallDirectory(Directory, ExpandConstant('{commonpf32}\Hi Tech Computers\Rest Touch\RestaurantPOS14'));
  if RegQueryStringValue(HKLM32, UninstallRoot + LegacyUninstallKey, 'InstallLocation', RegisteredDirectory) then
    Result := Result or SameInstallDirectory(Directory, RegisteredDirectory);
  if RegQueryStringValue(HKCU, UninstallRoot + LegacyUninstallKey, 'InstallLocation', RegisteredDirectory) then
    Result := Result or SameInstallDirectory(Directory, RegisteredDirectory);
#endif
end;

function RunningEditionProcesses: String;
var
  Locator, Services, Processes, Process: Variant;
  I: Integer;
begin
  Result := '';
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Services := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Services.ExecQuery('SELECT Name,ProcessId,ExecutablePath FROM Win32_Process WHERE Name=''RestaurantPOS14.exe''');
    for I := 0 to Processes.Count - 1 do
    begin
      Process := Processes.ItemIndex(I);
      if not VarIsNull(Process.ExecutablePath) then
        if IsThisEditionProcess(Process.ExecutablePath) then
        begin
          if Result <> '' then Result := Result + ', ';
          Result := Result + Process.Name + ' (PID ' + IntToStr(Process.ProcessId) + ')';
        end;
    end;
  except
    Log('Optional edition process listing unavailable: ' + GetExceptionMessage);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ErrorMessage, Running: String;
begin
  if CurStep = ssInstall then
  begin
    { Restart Manager has now had its normal opportunity to close file users. }
    Running := RunningEditionProcesses;
    if Running <> '' then
      RaiseException('The POS is still running: ' + Running + '. Finish any pending work, then close ' +
        'RestaurantPOS14.exe in Task Manager > Details, or restart Windows and run setup before opening the POS. ' +
        'Setup stopped before uninstalling or replacing the application.');
    ErrorMessage := '';
#if PosEdition == "Standard"
    ErrorMessage := RunLegacyUninstaller(HKLM32, LegacyUninstallKey);
    if ErrorMessage = '' then ErrorMessage := RunLegacyUninstaller(HKCU, LegacyUninstallKey);
#endif
    if ErrorMessage = '' then ErrorMessage := RunLegacyUninstaller(HKLM32, CurrentUninstallKey);
    if ErrorMessage = '' then ErrorMessage := RunLegacyUninstaller(HKCU, CurrentUninstallKey);
    if ErrorMessage <> '' then RaiseException(ErrorMessage);
    if PrerequisiteRestartRequired then
      RaiseException('Windows needs to restart after the old POS uninstall. Restart and run this setup again. ' +
        'Preserved files are kept in ' + LegacyBackupDirectory + '.');
  end;
#if PosEdition == "Online"
  if CurStep = ssInstall then
  begin
    { Reuse this PC's existing licence without replacing an Online licence. }
    Running := ExpandConstant('{commonpf32}\Hitech Computers\RestaurantPOS14');
    if not RegQueryStringValue(HKLM32, UninstallRoot + OtherUninstallKey, 'InstallLocation', Running) then
      if not RegQueryStringValue(HKCU, UninstallRoot + OtherUninstallKey, 'InstallLocation', Running) then
        Running := ExpandConstant('{commonpf32}\Hitech Computers\RestaurantPOS14');
    if (not FileExists(ExpandConstant('{app}\LC.txt'))) and FileExists(AddBackslash(Running) + 'LC.txt') then
    begin
      ForceDirectories(ExpandConstant('{app}'));
      if not FileCopy(AddBackslash(Running) + 'LC.txt', ExpandConstant('{app}\LC.txt'), True) then
        RaiseException('The existing licence could not be copied. Close applications using LC.txt and retry. The existing licence was preserved.');
    end;
  end;
#endif
  if CurStep = ssPostInstall then
    if not RestoreLegacyData then
      RaiseException('Some preserved files could not be restored. Your original files are retained at ' +
        LegacyBackupDirectory + '. Close applications using these files and restore them before starting the POS.');
end;

function NeedRestart: Boolean;
begin
  Result := PrerequisiteRestartRequired;
end;

function CanLaunchApplication: Boolean;
begin
  Result := not PrerequisiteRestartRequired;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and (RetainedLegacyDirectory <> '') then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 +
      'The old font/application files were retained at ' + RetainedLegacyDirectory +
      '. Start the updated POS from Hitech Computers in the Start menu.';
end;
