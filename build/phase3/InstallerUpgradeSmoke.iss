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

function InitializeSetup: Boolean;
var
  Target, Report: String;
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
    if not SaveStringToFile(Report, 'PASS|InstallerUpgradePolicy|Checks=' + IntToStr(Checks) +
      '|NoInstallUninstallRegistryOrProcessChanges' + #13#10 +
      'RunningPosReadOnly=' + RunningPosProcesses + #13#10, False) then
      RaiseException('Could not save smoke result');
  except
    SaveStringToFile(Report, 'FAIL|' + GetExceptionMessage, False);
  end;
end;
