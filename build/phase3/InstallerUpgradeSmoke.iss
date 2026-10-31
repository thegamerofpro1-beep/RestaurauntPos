[Setup]
AppId=CodexInstallerUpgradePolicySmoke
AppName=Installer upgrade policy smoke
AppVersion=1
DefaultDirName={tmp}\CodexInstallerUpgradePolicySmoke
PrivilegesRequired=lowest
Uninstallable=no
CreateUninstallRegKey=no
OutputDir=..\..\output\installer-tests
OutputBaseFilename=InstallerUpgradeSmoke
SetupLogging=yes

[Code]
const
  CurrentUninstallKey = '{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}_is1';
  LegacyUninstallKey = '{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}}_is1';

#include "..\..\installer\UpgradePolicy.iss"

var
  Checks: Integer;

procedure AssertPolicy(const Key, Directory, Uninstaller: String; Expected: Boolean);
begin
  if IsInPlaceUpgrade(Key, Directory, Uninstaller,
    'C:\Program Files (x86)\Hitech Computers\RestaurantPOS14') <> Expected then
    RaiseException('Unexpected in-place decision for ' + Key + ' / ' + Directory);
  Checks := Checks + 1;
end;

procedure AssertCommand(const Value, ExpectedFile, ExpectedParameters: String);
var
  FileName, Parameters: String;
begin
  SplitCommandLine(Value, FileName, Parameters);
  if (FileName <> ExpectedFile) or (Parameters <> ExpectedParameters) then
    RaiseException('Unexpected command parsing: ' + Value + ' -> ' + FileName);
  Checks := Checks + 1;
end;

function InitializeSetup: Boolean;
var
  Target, Report, Directory, FileName, Parameters, Marker: String;
  Code: Integer;
begin
  { Always abort before any installation, registry change, uninstall or application close. }
  Result := False;
  Report := ExpandConstant('{srcexe}') + '.result.txt';
  try
    Target := 'C:\Program Files (x86)\Hitech Computers\RestaurantPOS14';
    AssertPolicy(CurrentUninstallKey, Target, '', True);
    AssertPolicy(CurrentUninstallKey, Target + '\', '', True);
    AssertPolicy(CurrentUninstallKey, LowerCase(Target), '', True);
    AssertPolicy(LowerCase(CurrentUninstallKey), Target, '', True);
    AssertPolicy(CurrentUninstallKey, ' ' + Target + ' ', '', True);
    AssertPolicy(CurrentUninstallKey, Target + '\..\RestaurantPOS14', '', True);
    AssertPolicy(CurrentUninstallKey, '', Target + '\unins000.exe', True);
    AssertPolicy(CurrentUninstallKey, '', '', False);
    AssertPolicy(CurrentUninstallKey, 'D:\Other POS', Target + '\unins000.exe', False);
    AssertPolicy(CurrentUninstallKey, 'C:\Program Files (x86)\Hi Tech Computers\Rest Touch\RestaurantPOS14', '', False);
    AssertPolicy('{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}}_is1', Target, '', False);
    AssertPolicy('', Target, '', False);
    AssertPolicy('UnrelatedProduct', Target, '', False);
    if SameInstallDirectory('', '') then RaiseException('Empty directories matched');
    Checks := Checks + 1;
    AssertPolicy(CurrentUninstallKey, '"' + Target + '"', '', True);
    AssertCommand('"C:\Program Files (x86)\Hi Tech Computers\Rest Touch\unins000.exe" /SILENT',
      'C:\Program Files (x86)\Hi Tech Computers\Rest Touch\unins000.exe', '/SILENT');
    AssertCommand('C:\Program Files (x86)\Hi Tech Computers\Rest Touch\unins000.exe /SILENT',
      'C:\Program Files (x86)\Hi Tech Computers\Rest Touch\unins000.exe', '/SILENT');
    AssertCommand('C:\Program Files (x86)\Hi Tech Computers\Rest Touch\unins000.exe',
      'C:\Program Files (x86)\Hi Tech Computers\Rest Touch\unins000.exe', '');
    AssertCommand('C:\old.exe folder\unins001.exe /LOG="C:\logs\old.exe.txt"',
      'C:\old.exe folder\unins001.exe', '/LOG="C:\logs\old.exe.txt"');
    AssertCommand('%TEMP%\old POS\unins000.exe /VERYSILENT',
      GetEnv('TEMP') + '\old POS\unins000.exe', '/VERYSILENT');
    AssertCommand('C:\Program.exe /unexpected', '', '');
    AssertCommand('"C:\missing quote\unins000.exe', '', '');
    AssertCommand('', '', '');
    Directory := ExpandConstant('{src}\policy-file-fixture\old POS');
    if not ForceDirectories(Directory) then RaiseException('Fixture folder unavailable');
    if not SaveStringToFile(Directory + '\RestaurantPOS14.exe', 'not executable; file-presence fixture', False) then RaiseException('Fixture write failed');
    if not SaveStringToFile(Directory + '\unins000.exe', 'not executable; file-presence fixture', False) then RaiseException('Fixture write failed');
    FileName := 'C:\moved folder\unins000.exe';
    if not ResolveUninstallerFile(Directory, FileName) then RaiseException('Relocated uninstaller not found');
    if FileName <> Directory + '\unins000.exe' then RaiseException('Wrong uninstaller selected');
    Checks := Checks + 1;
    DeleteFile(Directory + '\unins000.exe');
    if not CanRetainMissingLegacy(LegacyUninstallKey, Directory, FileName, Target) then RaiseException('Missing legacy file retention rejected');
    Checks := Checks + 1;
    if CanRetainMissingLegacy(LegacyUninstallKey, Directory, FileName, Directory) then RaiseException('Same-folder retention should not bypass legacy ID migration');
    Checks := Checks + 1;
    if CanRetainMissingLegacy('UnknownProduct', Directory, FileName, Target) then RaiseException('Unknown product accepted');
    Checks := Checks + 1;
    DeleteFile(Directory + '\RestaurantPOS14.exe');
    if CanRetainMissingLegacy(LegacyUninstallKey, Directory, FileName, Target) then RaiseException('Unverified legacy folder accepted');
    Checks := Checks + 1;
    SaveStringToFile(Directory + '\RestaurantPOS14.exe', 'not executable; file-presence fixture', False);
    SaveStringToFile(Directory + '\IDAutomationHC39M.ttf', 'font-presence fixture; not registered', False);
    if not CanRetainLegacyFont(LegacyUninstallKey, Directory) then RaiseException('Legacy font retention rejected');
    Checks := Checks + 1;
    if CanRetainLegacyFont('UnknownProduct', Directory) then RaiseException('Unknown font owner accepted');
    Checks := Checks + 1;
    DeleteFile(Directory + '\IDAutomationHC39M.ttf');
    if CanRetainLegacyFont(LegacyUninstallKey, Directory) then RaiseException('Absent font reported present');
    Checks := Checks + 1;
    DeleteFile(Directory + '\RestaurantPOS14.exe');
    RemoveDir(Directory);
    Directory := ExpandConstant('{src}\unquoted legacy POS');
    if FileExists(Directory + '\unins000.exe') then
    begin
      Marker := Directory + '\launched.txt';
      DeleteFile(Marker);
      SplitCommandLine(Directory + '\unins000.exe "' + Marker + '"', FileName, Parameters);
      if not Exec(FileName, Parameters, '', SW_HIDE, ewWaitUntilTerminated, Code) then
        RaiseException('Real unquoted-path fixture launch failed: ' + IntToStr(Code));
      if (Code <> 0) or (not FileExists(Marker)) then RaiseException('Fixture did not complete');
      Checks := Checks + 1;
    end;
    if not SaveStringToFile(Report, 'PASS|InstallerUpgradePolicy|Checks=' + IntToStr(Checks) +
      '|NoProductOrSQLInstallOrCustomerProcessChanges' + #13#10 +
      'RunningPosReadOnly=' + RunningPosProcesses + #13#10, False) then
      RaiseException('Could not save smoke result');
  except
    SaveStringToFile(Report, 'FAIL|' + GetExceptionMessage, False);
  end;
end;
