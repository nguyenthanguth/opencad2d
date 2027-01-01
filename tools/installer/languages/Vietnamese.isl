; *** Inno Setup version 6.5.0+ Vietnamese messages ***
;
; Written for the setup of OpenCAD2D from the English Default.isl of Inno Setup 6, and licensed under the MIT licence of
; OpenCAD2D (LICENSE at the root of its repository). It is not the Vietnamese file of Inno Setup's unofficial
; translations, which states no licence of its own.

[LangOptions]
LanguageName=Tiếng Việt
LanguageID=$042A
LanguageCodePage=1258

[Messages]

; *** Application titles
SetupAppTitle=Cài đặt
SetupWindowTitle=Cài đặt - %1
UninstallAppTitle=Gỡ cài đặt
UninstallAppFullTitle=Gỡ cài đặt %1

; *** Misc. common
InformationTitle=Thông tin
ConfirmTitle=Xác nhận
ErrorTitle=Lỗi

; *** SetupLdr messages
SetupLdrStartupMessage=Bộ cài này sẽ cài %1. Bạn có muốn tiếp tục không?
LdrCannotCreateTemp=Không tạo được file tạm. Đã dừng cài đặt
LdrCannotExecTemp=Không chạy được file trong thư mục tạm. Đã dừng cài đặt
HelpTextNote=

; *** Startup error messages
LastErrorMessage=%1.%n%nLỗi %2: %3
SetupFileMissing=Thiếu file %1 trong thư mục cài đặt. Hãy khắc phục hoặc tải lại một bản mới của chương trình.
SetupFileCorrupt=Các file cài đặt đã bị hỏng. Hãy tải lại một bản mới của chương trình.
SetupFileCorruptOrWrongVer=Các file cài đặt đã bị hỏng, hoặc không hợp với phiên bản này của bộ cài. Hãy khắc phục hoặc tải lại một bản mới của chương trình.
InvalidParameter=Dòng lệnh có tham số không hợp lệ:%n%n%1
SetupAlreadyRunning=Bộ cài đang chạy rồi.
WindowsVersionNotSupported=Chương trình này không hỗ trợ phiên bản Windows trên máy của bạn.
WindowsServicePackRequired=Chương trình này cần %1 Service Pack %2 trở lên.
NotOnThisPlatform=Chương trình này không chạy được trên %1.
OnlyOnThisPlatform=Chương trình này phải chạy trên %1.
OnlyOnTheseArchitectures=Chương trình này chỉ cài được trên các bản Windows dành cho những kiến trúc bộ xử lý sau:%n%n%1
WinVersionTooLowError=Chương trình này cần %1 phiên bản %2 trở lên.
WinVersionTooHighError=Chương trình này không cài được trên %1 phiên bản %2 trở lên.
AdminPrivilegesRequired=Bạn phải đăng nhập bằng tài khoản quản trị để cài chương trình này.
PowerUserPrivilegesRequired=Bạn phải đăng nhập bằng tài khoản quản trị hoặc thuộc nhóm Power Users để cài chương trình này.
SetupAppRunningError=Bộ cài thấy %1 đang chạy.%n%nHãy đóng mọi cửa sổ của nó, rồi bấm OK để tiếp tục, hoặc Hủy để thoát.
UninstallAppRunningError=Trình gỡ cài đặt thấy %1 đang chạy.%n%nHãy đóng mọi cửa sổ của nó, rồi bấm OK để tiếp tục, hoặc Hủy để thoát.

; *** Startup questions
PrivilegesRequiredOverrideTitle=Chọn kiểu cài đặt
PrivilegesRequiredOverrideInstruction=Chọn kiểu cài đặt
PrivilegesRequiredOverrideText1=Có thể cài %1 cho mọi người dùng (cần quyền quản trị), hoặc chỉ cho bạn.
PrivilegesRequiredOverrideText2=Có thể cài %1 chỉ cho bạn, hoặc cho mọi người dùng (cần quyền quản trị).
PrivilegesRequiredOverrideAllUsers=Cài cho &mọi người dùng
PrivilegesRequiredOverrideAllUsersRecommended=Cài cho &mọi người dùng (nên chọn)
PrivilegesRequiredOverrideCurrentUser=Chỉ cài cho &tôi
PrivilegesRequiredOverrideCurrentUserRecommended=Chỉ cài cho &tôi (nên chọn)

; *** Misc. errors
ErrorCreatingDir=Bộ cài không tạo được thư mục "%1"
ErrorTooManyFilesInDir=Không tạo được file trong thư mục "%1" vì thư mục có quá nhiều file

; *** Setup common messages
ExitSetupTitle=Thoát bộ cài
ExitSetupMessage=Cài đặt chưa xong. Nếu thoát bây giờ, chương trình sẽ không được cài.%n%nBạn có thể chạy lại bộ cài lúc khác để cài cho xong.%n%nThoát bộ cài?
AboutSetupMenuItem=&Giới thiệu bộ cài...
AboutSetupTitle=Giới thiệu bộ cài
AboutSetupMessage=%1 phiên bản %2%n%3%n%nTrang chủ %1:%n%4
AboutSetupNote=
TranslatorNote=

; *** Buttons
ButtonBack=< &Quay lại
ButtonNext=&Tiếp >
ButtonInstall=&Cài đặt
ButtonOK=OK
ButtonCancel=Hủy
ButtonYes=&Có
ButtonYesToAll=Có cho tất &cả
ButtonNo=&Không
ButtonNoToAll=Khô&ng cho tất cả
ButtonFinish=&Hoàn tất
ButtonBrowse=&Duyệt...
ButtonWizardBrowse=D&uyệt...
ButtonNewFolder=Tạo thư &mục mới

; *** "Select Language" dialog messages
SelectLanguageTitle=Chọn ngôn ngữ cài đặt
SelectLanguageLabel=Chọn ngôn ngữ dùng trong lúc cài đặt.

; *** Common wizard text
ClickNext=Bấm Tiếp để tiếp tục, hoặc Hủy để thoát bộ cài.
BeveledLabel=
BrowseDialogTitle=Chọn thư mục
BrowseDialogLabel=Chọn một thư mục trong danh sách dưới đây, rồi bấm OK.
NewFolderName=Thư mục mới

; *** "Welcome" wizard page
WelcomeLabel1=Chào mừng bạn đến với trình cài đặt [name]
WelcomeLabel2=Bộ cài sẽ cài [name/ver] vào máy của bạn.%n%nNên đóng mọi ứng dụng khác trước khi tiếp tục.

; *** "Password" wizard page
WizardPassword=Mật khẩu
PasswordLabel1=Bộ cài này được bảo vệ bằng mật khẩu.
PasswordLabel3=Hãy nhập mật khẩu, rồi bấm Tiếp để tiếp tục. Mật khẩu phân biệt chữ hoa và chữ thường.
PasswordEditLabel=&Mật khẩu:
IncorrectPassword=Mật khẩu không đúng. Hãy thử lại.

; *** "License Agreement" wizard page
WizardLicense=Thỏa thuận giấy phép
LicenseLabel=Hãy đọc thông tin quan trọng sau trước khi tiếp tục.
LicenseLabel3=Hãy đọc Thỏa thuận giấy phép sau. Bạn phải chấp nhận các điều khoản của thỏa thuận này thì mới tiếp tục cài đặt được.
LicenseAccepted=Tôi &chấp nhận thỏa thuận
LicenseNotAccepted=Tôi &không chấp nhận thỏa thuận

; *** "Information" wizard pages
WizardInfoBefore=Thông tin
InfoBeforeLabel=Hãy đọc thông tin quan trọng sau trước khi tiếp tục.
InfoBeforeClickLabel=Khi đã sẵn sàng cài tiếp, bấm Tiếp.
WizardInfoAfter=Thông tin
InfoAfterLabel=Hãy đọc thông tin quan trọng sau trước khi tiếp tục.
InfoAfterClickLabel=Khi đã sẵn sàng cài tiếp, bấm Tiếp.

; *** "User Information" wizard page
WizardUserInfo=Thông tin người dùng
UserInfoDesc=Hãy nhập thông tin của bạn.
UserInfoName=&Tên người dùng:
UserInfoOrg=Tổ &chức:
UserInfoSerial=&Số sê-ri:
UserInfoNameRequired=Bạn phải nhập tên.

; *** "Select Destination Location" wizard page
WizardSelectDir=Chọn nơi cài đặt
SelectDirDesc=Cài [name] vào đâu?
SelectDirLabel3=Bộ cài sẽ cài [name] vào thư mục sau.
SelectDirBrowseLabel=Bấm Tiếp để tiếp tục. Nếu muốn chọn thư mục khác, bấm Duyệt.
DiskSpaceGBLabel=Cần ít nhất [gb] GB dung lượng đĩa trống.
DiskSpaceMBLabel=Cần ít nhất [mb] MB dung lượng đĩa trống.
CannotInstallToNetworkDrive=Bộ cài không cài được vào ổ đĩa mạng.
CannotInstallToUNCPath=Bộ cài không cài được vào đường dẫn UNC.
InvalidPath=Bạn phải nhập đường dẫn đầy đủ có ký tự ổ đĩa, ví dụ:%n%nC:\APP%n%nhoặc đường dẫn UNC dạng:%n%n\\server\share
InvalidDrive=Ổ đĩa hoặc đường dẫn UNC bạn chọn không tồn tại hoặc không truy cập được. Hãy chọn nơi khác.
DiskSpaceWarningTitle=Không đủ dung lượng đĩa
DiskSpaceWarning=Bộ cài cần ít nhất %1 KB trống để cài đặt, nhưng ổ đĩa đã chọn chỉ còn %2 KB.%n%nBạn vẫn muốn tiếp tục?
DirNameTooLong=Tên thư mục hoặc đường dẫn quá dài.
InvalidDirName=Tên thư mục không hợp lệ.
BadDirName32=Tên thư mục không được chứa các ký tự sau:%n%n%1
DirExistsTitle=Thư mục đã có
DirExists=Thư mục:%n%n%1%n%nđã có sẵn. Bạn vẫn muốn cài vào thư mục đó?
DirDoesntExistTitle=Thư mục chưa có
DirDoesntExist=Thư mục:%n%n%1%n%nchưa có. Bạn có muốn tạo thư mục đó không?

; *** "Select Components" wizard page
WizardSelectComponents=Chọn thành phần
SelectComponentsDesc=Cài những thành phần nào?
SelectComponentsLabel2=Chọn các thành phần muốn cài; bỏ chọn các thành phần không muốn cài. Bấm Tiếp khi đã sẵn sàng.
FullInstallation=Cài đầy đủ
CompactInstallation=Cài gọn
CustomInstallation=Cài tùy chọn
NoUninstallWarningTitle=Thành phần đã có
NoUninstallWarning=Bộ cài thấy các thành phần sau đã được cài trên máy:%n%n%1%n%nBỏ chọn chúng sẽ không gỡ chúng.%n%nBạn vẫn muốn tiếp tục?
ComponentSize1=%1 KB
ComponentSize2=%1 MB
ComponentsDiskSpaceGBLabel=Lựa chọn hiện tại cần ít nhất [gb] GB dung lượng đĩa.
ComponentsDiskSpaceMBLabel=Lựa chọn hiện tại cần ít nhất [mb] MB dung lượng đĩa.

; *** "Select Additional Tasks" wizard page
WizardSelectTasks=Chọn công việc thêm
SelectTasksDesc=Làm thêm những việc nào?
SelectTasksLabel2=Chọn những việc bộ cài làm thêm khi cài [name], rồi bấm Tiếp.

; *** "Select Start Menu Folder" wizard page
WizardSelectProgramGroup=Chọn thư mục trong Start Menu
SelectStartMenuFolderDesc=Đặt lối tắt của chương trình ở đâu?
SelectStartMenuFolderLabel3=Bộ cài sẽ tạo lối tắt của chương trình trong thư mục Start Menu sau.
SelectStartMenuFolderBrowseLabel=Bấm Tiếp để tiếp tục. Nếu muốn chọn thư mục khác, bấm Duyệt.
MustEnterGroupName=Bạn phải nhập tên thư mục.
GroupNameTooLong=Tên thư mục hoặc đường dẫn quá dài.
InvalidGroupName=Tên thư mục không hợp lệ.
BadGroupName=Tên thư mục không được chứa các ký tự sau:%n%n%1
NoProgramGroupCheck2=Không tạo thư mục trong &Start Menu

; *** "Ready to Install" wizard page
WizardReady=Sẵn sàng cài đặt
ReadyLabel1=Bộ cài đã sẵn sàng cài [name] vào máy của bạn.
ReadyLabel2a=Bấm Cài đặt để tiếp tục, hoặc bấm Quay lại nếu muốn xem hay đổi thiết lập.
ReadyLabel2b=Bấm Cài đặt để tiếp tục.
ReadyMemoUserInfo=Thông tin người dùng:
ReadyMemoDir=Nơi cài đặt:
ReadyMemoType=Kiểu cài đặt:
ReadyMemoComponents=Thành phần đã chọn:
ReadyMemoGroup=Thư mục Start Menu:
ReadyMemoTasks=Công việc thêm:

; *** TDownloadWizardPage wizard page and DownloadTemporaryFile
DownloadingLabel2=Đang tải file...
ButtonStopDownload=&Dừng tải
StopDownload=Bạn có chắc muốn dừng tải không?
ErrorDownloadAborted=Đã dừng tải
ErrorDownloadFailed=Tải không được: %1 %2
ErrorDownloadSizeFailed=Không lấy được kích thước: %1 %2
ErrorProgress=Tiến độ không hợp lệ: %1 trên %2
ErrorFileSize=Kích thước file không đúng: cần %1, thấy %2

; *** TExtractionWizardPage wizard page and ExtractArchive
ExtractingLabel=Đang giải nén...
ButtonStopExtraction=&Dừng giải nén
StopExtraction=Bạn có chắc muốn dừng giải nén không?
ErrorExtractionAborted=Đã dừng giải nén
ErrorExtractionFailed=Giải nén không được: %1

; *** Archive extraction failure details
ArchiveIncorrectPassword=Mật khẩu không đúng
ArchiveIsCorrupted=File nén đã bị hỏng
ArchiveUnsupportedFormat=Định dạng file nén không được hỗ trợ

; *** "Preparing to Install" wizard page
WizardPreparing=Đang chuẩn bị cài đặt
PreparingDesc=Bộ cài đang chuẩn bị cài [name] vào máy của bạn.
PreviousInstallNotCompleted=Việc cài hoặc gỡ một chương trình trước đó chưa xong. Bạn cần khởi động lại máy để hoàn tất việc đó.%n%nSau khi khởi động lại, hãy chạy lại bộ cài để cài [name].
CannotContinue=Bộ cài không thể tiếp tục. Hãy bấm Hủy để thoát.
ApplicationsFound=Các ứng dụng sau đang dùng những file mà bộ cài cần cập nhật. Nên để bộ cài tự đóng các ứng dụng này.
ApplicationsFound2=Các ứng dụng sau đang dùng những file mà bộ cài cần cập nhật. Nên để bộ cài tự đóng các ứng dụng này. Sau khi cài xong, bộ cài sẽ thử mở lại chúng.
CloseApplications=&Tự đóng các ứng dụng
DontCloseApplications=&Không đóng các ứng dụng
ErrorCloseApplications=Bộ cài không tự đóng được hết các ứng dụng. Nên đóng mọi ứng dụng đang dùng những file cần cập nhật trước khi tiếp tục.
PrepareToInstallNeedsRestart=Bộ cài cần khởi động lại máy. Sau khi khởi động lại, hãy chạy lại bộ cài để cài [name] cho xong.%n%nBạn có muốn khởi động lại ngay không?

; *** "Installing" wizard page
WizardInstalling=Đang cài đặt
InstallingLabel=Hãy đợi trong lúc bộ cài đưa [name] vào máy của bạn.

; *** "Setup Completed" wizard page
FinishedHeadingLabel=Hoàn tất cài đặt [name]
FinishedLabelNoIcons=Đã cài xong [name] vào máy của bạn.
FinishedLabel=Đã cài xong [name] vào máy của bạn. Bạn có thể mở ứng dụng bằng các lối tắt vừa tạo.
ClickFinish=Bấm Hoàn tất để thoát bộ cài.
FinishedRestartLabel=Để cài [name] cho xong, cần khởi động lại máy. Bạn có muốn khởi động lại ngay không?
FinishedRestartMessage=Để cài [name] cho xong, cần khởi động lại máy.%n%nBạn có muốn khởi động lại ngay không?
ShowReadmeCheck=Có, tôi muốn xem file README
YesRadio=&Có, khởi động lại máy ngay
NoRadio=&Không, tôi sẽ khởi động lại sau
RunEntryExec=Chạy %1
RunEntryShellExec=Xem %1

; *** "Setup Needs the Next Disk" stuff
ChangeDiskTitle=Bộ cài cần đĩa tiếp theo
SelectDiskLabel2=Hãy đưa Đĩa %1 vào rồi bấm OK.%n%nNếu các file của đĩa này nằm trong thư mục khác với thư mục dưới đây, hãy nhập đúng đường dẫn hoặc bấm Duyệt.
PathLabel=&Đường dẫn:
FileNotInDir2=Không tìm thấy file "%1" trong "%2". Hãy đưa đúng đĩa vào hoặc chọn thư mục khác.
SelectDirectoryLabel=Hãy chỉ ra nơi chứa đĩa tiếp theo.

; *** Installation phase messages
SetupAborted=Cài đặt chưa xong.%n%nHãy khắc phục lỗi rồi chạy lại bộ cài.
AbortRetryIgnoreSelectAction=Chọn cách xử lý
AbortRetryIgnoreRetry=&Thử lại
AbortRetryIgnoreIgnore=&Bỏ qua lỗi và tiếp tục
AbortRetryIgnoreCancel=Hủy cài đặt
RetryCancelSelectAction=Chọn cách xử lý
RetryCancelRetry=&Thử lại
RetryCancelCancel=Hủy

; *** Installation status messages
StatusClosingApplications=Đang đóng các ứng dụng...
StatusCreateDirs=Đang tạo thư mục...
StatusExtractFiles=Đang giải nén file...
StatusDownloadFiles=Đang tải file...
StatusCreateIcons=Đang tạo lối tắt...
StatusCreateIniEntries=Đang tạo các mục INI...
StatusCreateRegistryEntries=Đang tạo các mục registry...
StatusRegisterFiles=Đang đăng ký file...
StatusSavingUninstall=Đang lưu thông tin gỡ cài đặt...
StatusRunProgram=Đang hoàn tất cài đặt...
StatusRestartingApplications=Đang mở lại các ứng dụng...
StatusRollback=Đang hoàn tác các thay đổi...

; *** Misc. errors
ErrorInternal2=Lỗi nội bộ: %1
ErrorFunctionFailedNoCode=%1 thất bại
ErrorFunctionFailed=%1 thất bại; mã %2
ErrorFunctionFailedWithMessage=%1 thất bại; mã %2.%n%3
ErrorExecutingProgram=Không chạy được file:%n%1

; *** Registry errors
ErrorRegOpenKey=Lỗi khi mở khóa registry:%n%1\%2
ErrorRegCreateKey=Lỗi khi tạo khóa registry:%n%1\%2
ErrorRegWriteKey=Lỗi khi ghi vào khóa registry:%n%1\%2

; *** INI errors
ErrorIniEntry=Lỗi khi tạo mục INI trong file "%1".

; *** File copying errors
FileAbortRetryIgnoreSkipNotRecommended=&Bỏ qua file này (không nên)
FileAbortRetryIgnoreIgnoreNotRecommended=Bỏ qua &lỗi và tiếp tục (không nên)
SourceIsCorrupted=File nguồn đã bị hỏng
SourceDoesntExist=File nguồn "%1" không tồn tại
SourceVerificationFailed=Kiểm tra file nguồn không đạt: %1
VerificationSignatureDoesntExist=File chữ ký "%1" không tồn tại
VerificationSignatureInvalid=File chữ ký "%1" không hợp lệ
VerificationKeyNotFound=File chữ ký "%1" dùng một khóa không xác định
VerificationFileNameIncorrect=Tên file không đúng
VerificationFileTagIncorrect=Thẻ của file không đúng
VerificationFileSizeIncorrect=Kích thước file không đúng
VerificationFileHashIncorrect=Mã băm của file không đúng
ExistingFileReadOnly2=Không thay được file đang có vì nó được đặt chỉ đọc.
ExistingFileReadOnlyRetry=&Bỏ thuộc tính chỉ đọc rồi thử lại
ExistingFileReadOnlyKeepExisting=&Giữ file đang có
ErrorReadingExistingDest=Có lỗi khi đọc file đang có:
FileExistsSelectAction=Chọn cách xử lý
FileExists2=File đã có sẵn.
FileExistsOverwriteExisting=&Ghi đè file đang có
FileExistsKeepExisting=Giữ &file đang có
FileExistsOverwriteOrKeepAll=&Làm như vậy cho các lần trùng sau
ExistingFileNewerSelectAction=Chọn cách xử lý
ExistingFileNewer2=File đang có mới hơn file mà bộ cài định cài.
ExistingFileNewerOverwriteExisting=&Ghi đè file đang có
ExistingFileNewerKeepExisting=Giữ &file đang có (nên chọn)
ExistingFileNewerOverwriteOrKeepAll=&Làm như vậy cho các lần trùng sau
ErrorChangingAttr=Có lỗi khi đổi thuộc tính của file đang có:
ErrorCreatingTemp=Có lỗi khi tạo file trong thư mục đích:
ErrorReadingSource=Có lỗi khi đọc file nguồn:
ErrorCopying=Có lỗi khi chép file:
ErrorDownloading=Có lỗi khi tải file:
ErrorExtracting=Có lỗi khi giải nén:
ErrorReplacingExistingFile=Có lỗi khi thay file đang có:
ErrorRestartReplace=RestartReplace thất bại:
ErrorRenamingTemp=Có lỗi khi đổi tên file trong thư mục đích:
ErrorRegisterServer=Không đăng ký được DLL/OCX: %1
ErrorRegSvr32Failed=RegSvr32 thất bại với mã thoát %1
ErrorRegisterTypeLib=Không đăng ký được thư viện kiểu: %1

; *** Uninstall display name markings
UninstallDisplayNameMark=%1 (%2)
UninstallDisplayNameMarks=%1 (%2, %3)
UninstallDisplayNameMark32Bit=32-bit
UninstallDisplayNameMark64Bit=64-bit
UninstallDisplayNameMarkAllUsers=Mọi người dùng
UninstallDisplayNameMarkCurrentUser=Người dùng hiện tại

; *** Post-installation errors
ErrorOpeningReadme=Có lỗi khi mở file README.
ErrorRestartingComputer=Bộ cài không khởi động lại được máy. Bạn hãy tự khởi động lại.

; *** Uninstaller messages
UninstallNotFound=Không có file "%1". Không gỡ cài đặt được.
UninstallOpenError=Không mở được file "%1". Không gỡ cài đặt được
UninstallUnsupportedVer=Phiên bản trình gỡ này không đọc được định dạng của file nhật ký "%1". Không gỡ cài đặt được
UninstallUnknownEntry=Gặp một mục không xác định (%1) trong nhật ký gỡ cài đặt
ConfirmUninstall=Bạn có chắc muốn gỡ hoàn toàn %1 và mọi thành phần của nó không?
UninstallOnlyOnWin64=Bản cài này chỉ gỡ được trên Windows 64-bit.
OnlyAdminCanUninstall=Chỉ người dùng có quyền quản trị mới gỡ được bản cài này.
UninstallStatusLabel=Hãy đợi trong lúc %1 được gỡ khỏi máy của bạn.
UninstalledAll=Đã gỡ %1 khỏi máy của bạn.
UninstalledMost=Đã gỡ %1.%n%nCòn vài thành phần không gỡ được. Bạn có thể tự xóa chúng.
UninstalledAndNeedsRestart=Để gỡ %1 cho xong, cần khởi động lại máy.%n%nBạn có muốn khởi động lại ngay không?
UninstallDataCorrupted=File "%1" đã bị hỏng. Không gỡ cài đặt được

; *** Uninstallation phase messages
ConfirmDeleteSharedFileTitle=Xóa file dùng chung?
ConfirmDeleteSharedFile2=Hệ thống cho biết file dùng chung sau không còn chương trình nào dùng. Bạn có muốn xóa file này không?%n%nNếu vẫn còn chương trình dùng nó mà file bị xóa, chương trình đó có thể chạy không đúng. Nếu không chắc, hãy chọn Không. Để file lại trên máy không gây hại gì.
SharedFileNameLabel=Tên file:
SharedFileLocationLabel=Vị trí:
WizardUninstalling=Tiến trình gỡ cài đặt
StatusUninstalling=Đang gỡ %1...

; *** Shutdown block reasons
ShutdownBlockReasonInstallingApp=Đang cài %1.
ShutdownBlockReasonUninstallingApp=Đang gỡ %1.

[CustomMessages]

NameAndVersion=%1 phiên bản %2
AdditionalIcons=Lối tắt thêm:
CreateDesktopIcon=Tạo lối tắt trên &màn hình nền
CreateQuickLaunchIcon=Tạo lối tắt &Quick Launch
ProgramOnTheWeb=%1 trên web
UninstallProgram=Gỡ cài đặt %1
LaunchProgram=Mở %1
AssocFileExtension=&Liên kết %1 với phần mở rộng %2
AssocingFileExtension=Đang liên kết %1 với phần mở rộng %2...
AutoStartProgramGroupDescription=Khởi động:
AutoStartProgram=Tự chạy %1
AddonHostProgramNotFound=Không tìm thấy %1 trong thư mục bạn chọn.%n%nBạn vẫn muốn tiếp tục?
