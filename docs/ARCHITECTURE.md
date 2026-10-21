# Kiến trúc Nexalyt

Modular monolith: một desktop process, static composition, module boundaries kiểm tra được. Không tạo microservice, plugin loader hoặc privileged broker trong Phase 00.

```text
Nexalyt.Desktop (assembly Nexalyt, executable Nexalyt.exe)
  -> Nexalyt.Modules.Telemetry
      -> Nexalyt.Contracts
          -> Nexalyt.Domain
```

Arrows are direct ProjectReferences; ownership still governs transitive visibility. Domain has no app/Windows/UI dependency, including the new pure calculation core. Desktop is composition root; ViewModel receives an interface; views handle binding/lifecycle only. Contracts remain data/interfaces, no OS calls. Telemetry has an inactive default; synthetic provider moved to test fixtures and is excluded from shipping assemblies. No graph/project/package expansion in01A.

| Module tương lai | Sở hữu | Giao tiếp / hạn chế |
| --- | --- | --- |
| Inventory | Device/OS capabilities, redacted identity | Typed contracts, không serial mặc định |
| Telemetry | Scheduling, quality envelope, sample stream | Bounded channels; cancel/timeout; không I/O trên UI thread |
| Sensors | LHM adapter và capability | Optional; exact version; tách lỗi/rủi ro khỏi domain |
| Performance | PresentMon sessions, frame schema | Lifecycle riêng, chỉ stop session do app tạo |
| Diagnostics | Rules + evidence, confidence vocabulary | Consume contracts, không tự thao tác OS |
| Storage/Reporting | Schema, migrations, retention, export | Không dùng chung bảng tùy tiện giữa module |
| Recommendations / Optimization | Evidence-based advisory và controlled plans (05) | Không gọi OS trực tiếp; thực thi tương lai qua authorized executor |
| Safe Cleaner | Scan/space/cache/duplicates và scoped deletion design (04) | Scan-first; path/race/recovery gate trước writer |
| App & Startup Manager | Inventory, official uninstall/startup analysis (04) | Không arbitrary commands/process killer |
| Windows Health & Repair | Integrity/update/Defender/storage assessment (03–04) | Read-only mặc định; repair chỉ per-action consent/gates |
| History & Recovery | Snapshots, immutable journal, reports/recovery (01–06) | Durable evidence; rollback chỉ khi supported |
| Safe Action Executor | Authorization/allowlist/pre-post validation/journal (04–05) | Phase00 chỉ contracts/fake simulation; no broker/writer registered |

Chưa tạo empty project cho các module này: đây là ownership map, không là tính năng đã hoàn tất. Thêm module phải qua ADR, cập nhật graph allowlist và architecture tests. Không tham chiếu module triển khai khác; phối hợp ở composition root bằng interface/DTO. Shared kernel phải nhỏ, version được contracts nếu persist/export.

## Runtime tương lai

01B adds IObservationProvider/MetricObservation without breaking the inactive legacy UI contract. WindowsObservationProvider has injected read-only API seam, immediate overlap rejection and no queue/scheduler. The internal WindowsSystemReader has four pinned compile-only imports, no registration/factory. ADR0011 specifies provenance, per-metric timing, failures, source guard and missing native/worker/lab evidence. No graph/package/privilege expansion; future non-UI worker/hang containment belongs to01C before activation.

Explicit session lifecycle Created -> Starting -> Running -> Stopping -> Completed/Failed/Cancelled. Provider trả capability và lỗi có kiểu; không giả success. Cancel và dispose phải có timeout; driver/native hang có thể cần process isolation theo ADR, cancellation token không thể bảo đảm ngắt native call. Bounded queues drop policy và lost-count hiển thị cho báo cáo. Dispatcher cập nhật UI theo batch, không mỗi sensor tick.

01C implements typed MetricCard presentation and a single owned refresh worker inside the existing ViewModel; no extra orchestration/service abstraction. ADR0012 records UI affinity, bounded snapshot/identity checks, cancellation/terminal drain, source-preserving display freshness and the still-open hard-native-containment gate. Existing native imports remain unregistered. No queue/polling/persistence/OS hooks introduced; close/UI behavior still requires real UI tests after explicit permission.

## Offline data

Phase00 không ghi app data. Recording/history bắt đầu thiết kế và triển khai có gate từ 01; storage phục vụ recovery/journal trước actions04–05. Local store tương lai per-user dưới LocalAppData/Nexalyt, schema version, migration backup và atomic writes. Chọn SQLite hay định dạng khác phải qua ADR và test migration/quota/corruption trước khi thêm package. Retention và giới hạn storage nằm trong DATA-POLICY.md. Không cloud sync, analytics hoặc updater trong shell.

Owner-approved01E1 implements HistoryFrame validation/accounting and InMemoryHistoryBuffer inside existing Telemetry, with supplied-data tests only. See [history/recording spec](HISTORY-RECORDING.md), [ADR0013](adr/0013-bounded-history-recording-design.md). No project/interface/package/graph change or UI/runtime composition change. RAM is volatile; no queue/store/privacy projection to disk or migration implementation. SQLite remains an unselected research candidate.01E2/storage/native activation needs separate gates and authority; samples cannot replace pre-effect Safe Action journals.

01C2 now consumes that buffer from the existing Dashboard model under owner Product Delivery authority: worker-prepared immutable frames, bounded UI-owned snapshot/selected-metric list, read-only WPF table and explicit RAM clear/stop release (ADR0012 update). No new abstraction/project/dependency or live composition.01E2 remains separately blocked; volatile UI is not a persistent recorder or pre-effect journal.

## Dependency enforcement

Repository check xác minh ProjectReference allowlist và không package ứng dụng ở Phase 00; tests kiểm tra assembly references cốt lõi. Đây là lớp hỗ trợ review, không là sandbox bảo mật hay chứng minh không thể có mã nguy hiểm. Human review toàn bộ source/scripts/CI vẫn bắt buộc.
