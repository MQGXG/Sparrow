{ ============================================================
  Sparrow 安装向导 · 动效 D：全窗背景（596x432）逐帧动画

  由 Sparrow.iss 在 WizardMotion = "D" 时 #include。
  只有欢迎页播放动图，翻页时换回纯色底，保证表单页正文可读。

  WizardAnimated = "0" 时（帧缺失）只保留浅色排版，不加载任何图片，
  安装包照样能打，只是退回静态外观。
  ============================================================ }

const
  { TColor 是 $00BBGGRR：BrandNavy = #0E2250，BodyInk = #3A3F4A }
  BrandNavy = $0050220E;
  BodyInk   = $004A3F3A;
  MutedInk  = $00685F5B;
  TextLeft  = 26;
  TextWidth = 302;

{ 背景图左侧是浅色渐变，正文用深色字；排版和图片里的 Logo 共用 26px 左基线。 }
procedure ApplyLightTypography;
begin
  with WizardForm.WelcomeLabel1 do
  begin
    AutoSize := False;
    Left := ScaleX(TextLeft);
    Top := ScaleY(88);
    Width := ScaleX(TextWidth);
    Height := ScaleY(84);
    WordWrap := True;
    Alignment := taLeftJustify;
    Font.Name := 'Microsoft YaHei UI';
    Font.Size := 16;
    Font.Style := [fsBold];
    Font.Color := BrandNavy;
  end;

  with WizardForm.WelcomeLabel2 do
  begin
    AutoSize := False;
    Left := ScaleX(TextLeft);
    Top := ScaleY(186);
    Width := ScaleX(TextWidth);
    Height := ScaleY(190);
    WordWrap := True;
    Alignment := taLeftJustify;
    Font.Name := 'Microsoft YaHei UI';
    Font.Size := 9;
    Font.Color := BodyInk;
  end;

  WizardForm.PageNameLabel.Font.Name := 'Microsoft YaHei UI';
  WizardForm.PageNameLabel.Font.Size := 13;
  WizardForm.PageNameLabel.Font.Style := [fsBold];
  WizardForm.PageNameLabel.Font.Color := BrandNavy;

  WizardForm.PageDescriptionLabel.Font.Name := 'Microsoft YaHei UI';
  WizardForm.PageDescriptionLabel.Font.Size := 9;
  WizardForm.PageDescriptionLabel.Font.Color := MutedInk;

  WizardForm.FinishedHeadingLabel.Font.Color := BrandNavy;
  WizardForm.FinishedLabel.Font.Color := BodyInk;
end;

#if WizardAnimated == "1"

const
  MotionFrames = 20;
  MotionInterval = 250;

var
  BackFrames: array of TPngImage;
  OneBackFrame: TArrayOfGraphic;
  EmptyBackFrame: TArrayOfGraphic;
  BackIndex: Integer;
  BackTimerOn: Boolean;

function SetTimer(hWnd: HWND; nIDEvent: UINT_PTR; uElapse: UINT; lpTimerFunc: NativeInt): UINT_PTR;
  external 'SetTimer@user32.dll stdcall';
function KillTimer(hWnd: HWND; uIDEvent: UINT_PTR): Boolean;
  external 'KillTimer@user32.dll stdcall';

procedure LoadBackFrames;
var
  I: Integer;
  Name: String;
begin
  SetLength(BackFrames, MotionFrames);
  SetLength(OneBackFrame, 1);
  SetLength(EmptyBackFrame, 0);
  for I := 0 to MotionFrames - 1 do
  begin
    Name := Format('d%.3d.png', [I + 1]);
    ExtractTemporaryFile(Name);
    BackFrames[I] := TPngImage.Create;
    BackFrames[I].LoadFromFile(ExpandConstant('{tmp}\') + Name);
  end;
end;

procedure ShowBackFrame(Index: Integer);
begin
  OneBackFrame[0] := BackFrames[Index];
  WizardSetBackImage(OneBackFrame, True, True, 255);
end;

procedure OnBackTimer(Arg1: HWND; Arg2: UINT; Arg3: UINT_PTR; Arg4: DWORD);
begin
  if not BackTimerOn then
    Exit;
  Inc(BackIndex);
  if BackIndex >= MotionFrames then
    BackIndex := 0;
  ShowBackFrame(BackIndex);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpWelcome then
  begin
    if not BackTimerOn then
    begin
      BackTimerOn := True;
      SetTimer(0, 0, MotionInterval, CreateCallback(@OnBackTimer));
    end;
    ShowBackFrame(BackIndex);
  end
  else
  begin
    if BackTimerOn then
    begin
      KillTimer(0, 0);
      BackTimerOn := False;
    end;
    WizardSetBackImage(EmptyBackFrame, True, True, 255);
    { 高 DPI 下只清空背景数组不会立即擦掉上一页的残影，
      会留在页头盖住标题；强制重绘一次，保证表单页干净。 }
    WizardForm.Refresh;
  end;
end;

procedure DeinitializeSetup;
begin
  KillTimer(0, 0);
end;

#endif

procedure InitializeWizard;
begin
#if WizardAnimated == "1"
  LoadBackFrames;
  BackIndex := 0;
  BackTimerOn := True;
  SetTimer(0, 0, MotionInterval, CreateCallback(@OnBackTimer));
#endif
  ApplyLightTypography;
end;
