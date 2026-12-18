<div align="center">
  <img src="website/brand.svg" width="76" height="76" alt="Nexalyt">
  <h1>Nexalyt</h1>
  <p><strong>System Performance Suite</strong></p>
  <p>Hiểu máy. Chọn đúng việc.</p>
  <p><a href="https://github.com/Diablo-Loc/Nexalyt-Releases/releases/latest">Tải cho Windows</a> · <a href="https://diablo-loc.github.io/Nexalyt/">Website</a> · <a href="https://diablo-loc.github.io/Nexalyt/guide.html">Video & hướng dẫn</a> · <a href="README.md">English</a></p>
</div>

Nexalyt là ứng dụng Windows native giúp theo dõi hệ thống, phân tích gameplay, xem bằng chứng chẩn đoán và bảo trì có kiểm soát. Từ dấu hiệu đang gặp, bạn có thể mở đúng công cụ, xem trước tác động, xác nhận rồi kiểm tra kết quả.

**Miễn phí toàn bộ tính năng. Không Premium, không đăng nhập bắt buộc.** Theo dõi và chẩn đoán Local hoạt động ngoại tuyến. Gửi báo cáo, kiểm tra phiên bản và Gemini tùy chọn có kết nối mạng riêng.

![Tổng quan Nexalyt 1.0.0; danh sách tiến trình đã ẩn vì riêng tư](website/media/overview.webp)

*Ảnh EXE thật trên máy chụp; không phải kết quả dự kiến cho máy bạn. Website có video không lời 2:22 với phụ đề VI/EN và hướng dẫn từng công cụ.*

## Tải & bắt đầu

1. Tải [bộ cài 1.0.6 Windows x64](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/download/v1.0.6/Nexalyt-1.0.6-win-x64-setup.exe) từ repo phát hành chính thức. ZIP source trong repo này **không phải bộ cài**.
2. Đối chiếu [SHA256SUMS](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/download/v1.0.6/SHA256SUMS.txt) khi cần xác minh tệp. Đóng app cũ rồi chạy Setup; đọc lựa chọn cảm biến PawnIO và UAC nếu có.
3. Mở app bằng quyền thường trên Windows 11 x64, chờ nguồn khởi tạo. Cài đặt có Tiếng Việt/English và chế độ Tiết kiệm.
4. Dùng Tổng quan để xem số đo hiện tại. N/A hoặc dữ liệu cũ cần xem nguồn, không coi là 0 hay kết luận máy hỏng/khỏe.

Bộ cài hiện **chưa có chữ ký số thương mại**. SHA256 không thay thế chữ ký nhà phát hành. Không tắt bảo vệ Windows để cài hoặc lấy cảm biến. Xem [release notes và giới hạn](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.6).

## Các công cụ

| Khu vực | Dùng để |
| --- | --- |
| Tổng quan & Hardware Monitor | CPU/RAM/GPU, cảm biến được hỗ trợ, chất lượng nguồn, biểu đồ Live và ghi số liệu |
| Gaming Lab | Thu PresentMon/ETW, FPS, frametime, 1% Low/P99, bối cảnh spike, so sánh phiên/khoảng gameplay |
| Diagnostics | Phân biệt bằng chứng và nghi vấn, đối chiếu sự kiện Windows, giữ phiên khi mở Gaming Lab; Gemini tùy chọn |
| Dọn dẹp & Tối ưu | Dọn có xem trước, kiểm tra/sửa Windows chính thức, ứng dụng/khởi động và Làm mới Windows có kiểm soát |
| Tối ưu chuyên sâu | Deep Storage, gỡ ứng dụng/phần dư, Services/Autoruns, tweaks, GPU theo ứng dụng, Power Plan |
| Lịch sử & Hỗ trợ | Xem/xuất bản ghi, lịch sử bảo trì/khôi phục, báo lỗi có xem trước và xuất ZIP dự phòng |

## Quyền kiểm soát & giới hạn

- Không có điểm sức khỏe toàn năng, hứa sửa mọi lỗi hoặc cam kết tăng FPS khi chưa đo. Thư mục lớn không mặc định là rác; sự kiện gần nhau chưa chứng minh nguyên nhân.
- Cảm biến phụ thuộc phần cứng, driver, quyền và định danh nguồn. Không ghép số đo từ GPU khác adapter; thiếu GPU Busy/Wait vẫn là thiếu.
- Thay đổi hệ thống có phạm vi/xác nhận. Khôi phục khi được hỗ trợ; xóa vĩnh viễn và một số sửa chữa không có Undo.
- Báo lỗi giữ cục bộ và chỉ gửi khi bạn đồng ý. Kiểm tra tệp/ảnh trước khi gửi; xuất ZIP nếu cần. Không tự thu API key, tài liệu hoặc ảnh màn hình.
- Mặc định software rendering. Kiểm chứng đa phần cứng, DPI và phiên dài còn giới hạn. Lỗi CPU dừng Live từng gặp ở Windows thứ hai **chưa được thử lại trên chính bản Windows đó**.

## Cập nhật & gỡ cài đặt

Với bản cài từ 1.0.4, Nexalyt kiểm tra kênh Stable khi mở, xác thực chữ ký gói rồi cài và mở lại. Windows có thể hỏi quyền quản trị. Có thể hoãn hoặc tắt trong Cài đặt. Bản 1.0.3 trở về trước cần nâng cấp thủ công một lần. Xem [cơ chế khôi phục](docs/AUTOMATIC-UPDATES.md).

Gỡ qua Windows Settings → Apps. Cấu hình, lịch sử và tệp xuất được giữ; không tự gỡ driver dùng chung hoặc xóa rộng dữ liệu tài khoản.

## Mã nguồn & đóng góp

Repo này chứa source và website. Repo [Nexalyt-Releases](https://github.com/Diablo-Loc/Nexalyt-Releases) chỉ phân phối bộ cài. Source được công khai để đọc, nhưng không tự cấp giấy phép MIT/Apache hoặc quyền tái phân phối. Xem [chính sách giấy phép](LICENSE-DECISION.md) và [giấy phép bên thứ ba](THIRD-PARTY-NOTICES.md).

Hướng dẫn build và kiến trúc nằm trong [README English](README.md#build-from-source). Bản build phát triển mặc định inactive/N/A; không sao chép manifest riêng của máy khác hoặc nới guard để kích hoạt. Xem [đóng góp](CONTRIBUTING.md) và [quy trình Git/phát hành](docs/GIT-WORKFLOW.md).

## Hỗ trợ

**Nguyễn Đăk Lộc** · [nexalyt.support@gmail.com](mailto:nexalyt.support@gmail.com)

Mở **Hỗ trợ & Góp ý** trong app để xem trước rồi gửi, hoặc xuất ZIP. [GitHub Issues](https://github.com/Diablo-Loc/Nexalyt/issues) dành cho mô tả lỗi/góp ý công khai; thông tin riêng hoặc vấn đề bảo mật gửi email theo [SECURITY.md](SECURITY.md). Nêu phiên bản, kết quả mong đợi/thực tế và các bước tái hiện tối thiểu. Không đăng API key, log chưa lọc hoặc ảnh riêng tư. Không cam kết thời gian phản hồi cố định.
