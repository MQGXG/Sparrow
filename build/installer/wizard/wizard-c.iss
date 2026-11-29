{ ============================================================
  Sparrow 安装向导 · 动效 C：左侧竖图（202x386）逐帧动画

  由 Sparrow.iss 在 WizardMotion = "C" 时 #include。
  帧文件在打包时以 dontcopy 方式嵌入，安装时解到 %TEMP%。
  ============================================================ }

const
  MotionFrames = 20;
  MotionInterval = 250;

var
  LeftFrames: array of TPngImage;
  LeftIndex: Integer;

function SetTimer(hWnd: HWND; nIDEvent: UINT_PTR; uElapse: UINT; lpTimerFunc: NativeInt): UINT_PTR;
  external 'SetTimer@user32.dll stdcall';
function KillTimer(hWnd: HWND; uIDEvent: UINT_PTR): Boolean;
  external 'KillTimer@user32.dll stdcall';

procedure LoadLeftFrames;
var
  I: Integer;
  Name: String;
begin
  SetLength(LeftFrames, MotionFrames);
  for I := 0 to MotionFrames - 1 do
  begin
    Name := Format('c%.3d.png', [I + 1]);
    ExtractTemporaryFile(Name);
    LeftFrames[I] := TPngImage.Create;
    LeftFrames[I].LoadFromFile(ExpandConstant('{tmp}\') + Name);
  end;
end;

procedure ApplyLeftFrame(Index: Integer);
begin
  { 帧只有 100% 一档，高 DPI 让控件拉伸，避免出现留白边 }
  WizardForm.WizardBitmapImage.Stretch := True;
  WizardForm.WizardBitmapImage2.Stretch := True;
  WizardForm.WizardBitmapImage.PngImage := LeftFrames[Index];
  WizardForm.WizardBitmapImage2.PngImage := LeftFrames[Index];
end;

procedure OnLeftTimer(Arg1: HWND; Arg2: UINT; Arg3: UINT_PTR; Arg4: DWORD);
begin
  Inc(LeftIndex);
  if LeftIndex >= MotionFrames then
    LeftIndex := 0;
  ApplyLeftFrame(LeftIndex);
end;

procedure InitializeWizard;
begin
  LoadLeftFrames;
  LeftIndex := 0;
  ApplyLeftFrame(0);
  SetTimer(0, 0, MotionInterval, CreateCallback(@OnLeftTimer));
end;

procedure DeinitializeSetup;
begin
  KillTimer(0, 0);
end;
