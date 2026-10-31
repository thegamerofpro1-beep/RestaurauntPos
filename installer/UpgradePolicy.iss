function SameInstallDirectory(const Left, Right: String): Boolean;
begin
  Result := (Trim(Left) <> '') and (Trim(Right) <> '') and
    (CompareText(RemoveBackslashUnlessRoot(ExpandFileName(Trim(Left))),
      RemoveBackslashUnlessRoot(ExpandFileName(Trim(Right)))) = 0);
end;

function IsInPlaceUpgrade(const KeyName, InstallDirectory,
  UninstallerFile, TargetDirectory: String): Boolean;
var
  PreviousDirectory: String;
begin
  PreviousDirectory := InstallDirectory;
  if Trim(PreviousDirectory) = '' then
    PreviousDirectory := ExtractFileDir(UninstallerFile);
  Result := (CompareText(KeyName, CurrentUninstallKey) = 0) and
    SameInstallDirectory(PreviousDirectory, TargetDirectory);
end;

function RunningPosProcesses: String;
var
  Locator, Services, Processes, Process: Variant;
  I: Integer;
begin
  Result := '';
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Services := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Services.ExecQuery(
      'SELECT Name,ProcessId FROM Win32_Process WHERE Name=''RestaurantPOS14.exe''');
    for I := 0 to Processes.Count - 1 do
    begin
      Process := Processes.ItemIndex(I);
      if Result <> '' then Result := Result + ', ';
      Result := Result + Process.Name + ' (PID ' + IntToStr(Process.ProcessId) + ')';
    end;
  except
    { Restart Manager still checks file users if WMI is unavailable. No process is killed. }
    Log('Optional POS process listing unavailable: ' + GetExceptionMessage);
  end;
end;
