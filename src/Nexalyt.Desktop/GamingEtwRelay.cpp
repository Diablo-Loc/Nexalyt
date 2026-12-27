#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shlobj.h>
#include <bcrypt.h>
#include <aclapi.h>
#include <evntrace.h>
#include <cstddef>
#include <cstdio>
#include <sddl.h>
#include <array>
#include <cwchar>
#include <string>
#include <vector>

namespace {
class Handle {
public:
    explicit Handle(HANDLE value = nullptr) noexcept : value_(value) {}
    ~Handle() { if (valid()) CloseHandle(value_); }
    Handle(const Handle&) = delete;
    Handle& operator=(const Handle&) = delete;
    bool valid() const { return value_ && value_ != INVALID_HANDLE_VALUE; }
    HANDLE get() const { return value_; }
private:
    HANDLE value_;
};

constexpr DWORD kCleanupUnconfirmed = 21;
constexpr wchar_t kHelperName[] = L"\\Nexalyt\\ui\\gaming\\Nexalyt.GamingEtwRelay.exe";
constexpr wchar_t kCollector[] = L"\\Nexalyt\\ui\\gaming\\PresentMon-2.6.0-x64.exe";

bool ParseNumber(const wchar_t* value, unsigned long long& result) {
    result = 0;
    if (!*value) return false;
    while (*value) {
        if (*value < L'0' || *value > L'9' || result > (MAXULONGLONG - (*value - L'0')) / 10) return false;
        result = result * 10 + (*value++ - L'0');
    }
    return result != 0;
}

bool NonceValid(const std::wstring& value) {
    if (value.size() != 32) return false;
    for (auto ch : value) if (!(ch >= L'0' && ch <= L'9') && !(ch >= L'a' && ch <= L'f')) return false;
    return true;
}

bool CheckIdentity(HANDLE process, unsigned long long expected) {
    FILETIME created{}, exited{}, kernel{}, user{};
    return GetProcessTimes(process, &created, &exited, &kernel, &user) &&
        ((static_cast<unsigned long long>(created.dwHighDateTime) << 32) | created.dwLowDateTime) == expected &&
        WaitForSingleObject(process, 0) == WAIT_TIMEOUT;
}

bool UsesPath(HANDLE process, const std::wstring& expected) {
    std::array<wchar_t, 1024> image{};
    DWORD count = static_cast<DWORD>(image.size());
    return QueryFullProcessImageNameW(process, 0, image.data(), &count) &&
        _wcsicmp(image.data(), expected.c_str()) == 0;
}

HANDLE OpenPipe(const std::wstring& name, DWORD access, DWORD parent) {
    HANDLE pipe = CreateFileW(name.c_str(), access | FILE_READ_ATTRIBUTES, 0, nullptr, OPEN_EXISTING,
        SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, nullptr);
    if (pipe == INVALID_HANDLE_VALUE) return nullptr;
    ULONG server = 0;
    if (!GetNamedPipeServerProcessId(pipe, &server) || server != parent) {
        CloseHandle(pipe);
        return nullptr;
    }
    return pipe;
}

bool TrustedWriter(PSID sid, PSID installer) {
    return sid && (IsWellKnownSid(sid, WinLocalSystemSid) || IsWellKnownSid(sid, WinBuiltinAdministratorsSid) ||
        (installer && EqualSid(sid, installer)));
}

bool Protected(HANDLE object) {
    FILE_ATTRIBUTE_TAG_INFO info{};
    if (!GetFileInformationByHandleEx(object, FileAttributeTagInfo, &info, sizeof(info)) ||
        (info.FileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0) return false;
    PSID owner = nullptr, installer = nullptr;
    PACL dacl = nullptr;
    PSECURITY_DESCRIPTOR descriptor = nullptr;
    if (GetSecurityInfo(object, SE_FILE_OBJECT, OWNER_SECURITY_INFORMATION | DACL_SECURITY_INFORMATION,
        &owner, nullptr, &dacl, nullptr, &descriptor) != ERROR_SUCCESS) return false;
    ConvertStringSidToSidW(L"S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", &installer);
    bool valid = dacl && TrustedWriter(owner, installer);
    constexpr DWORD mutate = FILE_WRITE_DATA | FILE_APPEND_DATA | FILE_DELETE_CHILD | FILE_WRITE_EA |
        FILE_WRITE_ATTRIBUTES | DELETE | WRITE_DAC | WRITE_OWNER | GENERIC_WRITE | GENERIC_ALL;
    for (DWORD index = 0; valid && index < dacl->AceCount; index++) {
        void* raw = nullptr;
        if (!GetAce(dacl, index, &raw)) { valid = false; break; }
        const auto header = static_cast<ACE_HEADER*>(raw);
        if ((header->AceFlags & INHERIT_ONLY_ACE) != 0 || header->AceType == ACCESS_DENIED_ACE_TYPE) continue;
        if (header->AceType != ACCESS_ALLOWED_ACE_TYPE) { valid = false; break; }
        const auto allow = static_cast<ACCESS_ALLOWED_ACE*>(raw);
        if ((allow->Mask & mutate) != 0 && !TrustedWriter(&allow->SidStart, installer)) valid = false;
    }
    if (installer) LocalFree(installer);
    LocalFree(descriptor);
    return valid;
}

HANDLE OpenFolder(const std::wstring& path) {
    return CreateFileW(path.c_str(), READ_CONTROL | FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE,
        nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS, nullptr);
}

bool CollectorMatches(HANDLE file, const std::wstring& path) {
    LARGE_INTEGER size{};
    std::array<wchar_t, 1024> finalPath{};
    const auto length = GetFinalPathNameByHandleW(file, finalPath.data(), static_cast<DWORD>(finalPath.size()),
        FILE_NAME_NORMALIZED | VOLUME_NAME_DOS);
    if (!GetFileSizeEx(file, &size) || size.QuadPart != 980320 || length == 0 || length >= finalPath.size() ||
        _wcsicmp(finalPath.data(), (L"\\\\?\\" + path).c_str()) != 0) return false;
    constexpr std::array<unsigned char, 32> expected{
        0xb2,0xa7,0x06,0xbc,0x6a,0xd4,0x75,0x74,0x9e,0x3b,0x7e,0x34,0x09,0x26,0x3a,0xa1,
        0xe6,0x90,0x6d,0x45,0xbd,0xcf,0x99,0x3f,0x6d,0xbc,0x0f,0x66,0x01,0x88,0xf1,0xaf};
    BCRYPT_ALG_HANDLE algorithm = nullptr;
    BCRYPT_HASH_HANDLE digest = nullptr;
    if (BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, nullptr, 0) < 0) return false;
    bool matches = false;
    if (BCryptCreateHash(algorithm, &digest, nullptr, 0, nullptr, 0, 0) >= 0) {
        std::array<unsigned char, 32 * 1024> scratch{};
        std::array<unsigned char, expected.size()> actual{};
        DWORD count = 0;
        bool ok = true;
        do {
            ok = ReadFile(file, scratch.data(), static_cast<DWORD>(scratch.size()), &count, nullptr) &&
                (count == 0 || BCryptHashData(digest, scratch.data(), count, 0) >= 0);
        } while (ok && count != 0);
        matches = ok && BCryptFinishHash(digest, actual.data(), static_cast<ULONG>(actual.size()), 0) >= 0 && expected == actual;
        BCryptDestroyHash(digest);
    }
    BCryptCloseAlgorithmProvider(algorithm, 0);
    return matches;
}

bool Start(const std::wstring& path, std::wstring args, HANDLE input, HANDLE output,
    HANDLE error, PROCESS_INFORMATION& process) {
    const auto directory = path.substr(0, path.find_last_of(L'\\'));
    std::wstring command = L"\"" + path + L"\" " + args;
    STARTUPINFOEXW startup{};
    startup.StartupInfo.cb = sizeof(startup);
    startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
    startup.StartupInfo.hStdInput = input;
    startup.StartupInfo.hStdOutput = output;
    startup.StartupInfo.hStdError = error;
    SIZE_T bytes = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &bytes);
    if (bytes == 0) return false;
    std::vector<unsigned char> buffer(bytes);
    startup.lpAttributeList = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(buffer.data());
    if (!InitializeProcThreadAttributeList(startup.lpAttributeList, 1, 0, &bytes)) return false;
    HANDLE inherited[] = { input, output, error };
    const bool restricted = UpdateProcThreadAttribute(startup.lpAttributeList, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST,
        inherited, sizeof(inherited), nullptr, nullptr) != FALSE;
    std::array<wchar_t, MAX_PATH> windows{};
    const auto length = GetWindowsDirectoryW(windows.data(), static_cast<UINT>(windows.size()));
    bool started = false;
    if (restricted && length > 0 && length < windows.size()) {
        std::wstring environment = L"SystemRoot=";
        environment.append(windows.data(), length).push_back(L'\0');
        environment.append(L"WINDIR=").append(windows.data(), length).push_back(L'\0');
        environment.push_back(L'\0');
        started = CreateProcessW(path.c_str(), command.data(), nullptr, nullptr, TRUE,
            EXTENDED_STARTUPINFO_PRESENT | CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT, environment.data(),
            directory.c_str(), &startup.StartupInfo, &process) != FALSE;
    }
    DeleteProcThreadAttributeList(startup.lpAttributeList);
    return started;
}

HANDLE InheritableCopy(HANDLE source) {
    HANDLE result = nullptr;
    return DuplicateHandle(GetCurrentProcess(), source, GetCurrentProcess(), &result, 0, TRUE, DUPLICATE_SAME_ACCESS)
        ? result : nullptr;
}

ULONG ControlOwnedSession(const std::wstring& session, ULONG operation, EVENT_TRACE_PROPERTIES* properties = nullptr) {
    struct {
        EVENT_TRACE_PROPERTIES properties;
        wchar_t logger[1024];
        wchar_t file[1024];
    } buffer{};
    buffer.properties.Wnode.BufferSize = sizeof(buffer);
    buffer.properties.LoggerNameOffset = offsetof(decltype(buffer), logger);
    buffer.properties.LogFileNameOffset = offsetof(decltype(buffer), file);
    const auto status = ControlTraceW(0, session.c_str(), &buffer.properties, operation);
    if (status == ERROR_SUCCESS && properties) *properties = buffer.properties;
    return status;
}

void ReportPreStopEtw(HANDLE channel, const EVENT_TRACE_PROPERTIES& properties) {
    std::array<char, 80> line{};
    const auto count = std::snprintf(line.data(), line.size(), "\nNEXALYT_ETW_PRESTOP %lu %lu\n",
        properties.EventsLost, properties.RealTimeBuffersLost);
    DWORD written = 0;
    if (count > 0 && static_cast<size_t>(count) < line.size()) {
        WriteFile(channel, line.data(), static_cast<DWORD>(count), &written, nullptr);
    }
}

DWORD CheckCaptureExit(HANDLE child, const std::wstring& session) {
    DWORD exit = 0;
    const bool readExit = GetExitCodeProcess(child, &exit) != FALSE;
    if (ControlOwnedSession(session, EVENT_TRACE_CONTROL_QUERY) != ERROR_WMI_INSTANCE_NOT_FOUND) {
        ControlOwnedSession(session, EVENT_TRACE_CONTROL_STOP);
        return kCleanupUnconfirmed;
    }
    return readExit && exit == 0 ? 0 : 8;
}

void RequestPresentMonShutdown(const PROCESS_INFORMATION& capture) {
    // PresentMon 2.6.0 posts this same message to its private message-only window.
    HWND window = nullptr;
    while ((window = FindWindowExW(HWND_MESSAGE, window, L"PresentMon", L"PresentMonWnd")) != nullptr) {
        DWORD pid = 0;
        const DWORD thread = GetWindowThreadProcessId(window, &pid);
        if (pid == capture.dwProcessId && thread == capture.dwThreadId &&
            WaitForSingleObject(capture.hProcess, 0) == WAIT_TIMEOUT) {
            PostMessageW(window, WM_QUIT, 0, 0);
            return;
        }
    }
}
}

int wmain(int argc, wchar_t* argv[]) {
    // Only a fixed opt-in token is accepted. No caller-provided option reaches PresentMon.
    if ((argc != 7 && argc != 8) || !NonceValid(argv[1])) return 2;
    const bool gpuTiming = argc == 8;
    if (gpuTiming && wcscmp(argv[7], L"gpu") != 0) return 2;
    unsigned long long parentPid = 0, parentTime = 0, targetPid = 0, targetTime = 0, seconds = 0;
    if (!ParseNumber(argv[2], parentPid) || !ParseNumber(argv[3], parentTime) || !ParseNumber(argv[4], targetPid) ||
        !ParseNumber(argv[5], targetTime) || (!ParseNumber(argv[6], seconds) && wcscmp(argv[6], L"0") != 0) ||
        (seconds != 0 && (seconds < 10 || seconds > 3600)) || parentPid > MAXDWORD || targetPid > MAXDWORD || parentPid == targetPid) return 2;

    PWSTR programFiles = nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_ProgramFiles, KF_FLAG_DONT_VERIFY, nullptr, &programFiles))) return 3;
    const std::wstring root(programFiles);
    CoTaskMemFree(programFiles);
    std::array<wchar_t, 1024> ownPath{};
    const auto ownSize = GetModuleFileNameW(nullptr, ownPath.data(), static_cast<DWORD>(ownPath.size()));
    if (ownSize == 0 || ownSize == ownPath.size() || _wcsicmp(ownPath.data(), (root + kHelperName).c_str()) != 0) return 3;

    Handle installation(OpenFolder(root + L"\\Nexalyt"));
    Handle ui(OpenFolder(root + L"\\Nexalyt\\ui"));
    Handle gaming(OpenFolder(root + L"\\Nexalyt\\ui\\gaming"));
    if (!installation.valid() || !ui.valid() || !gaming.valid() ||
        !Protected(installation.get()) || !Protected(ui.get()) || !Protected(gaming.get())) return 3;

    const auto parentId = static_cast<DWORD>(parentPid);
    const auto targetId = static_cast<DWORD>(targetPid);
    Handle parent(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, parentId));
    Handle target(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, targetId));
    DWORD parentSession = 0, targetSession = 0, mySession = 0;
    if (!parent.valid() || !target.valid() || !CheckIdentity(parent.get(), parentTime) || !CheckIdentity(target.get(), targetTime) ||
        !UsesPath(parent.get(), root + L"\\Nexalyt\\ui\\Nexalyt.exe") ||
        !ProcessIdToSessionId(parentId, &parentSession) || !ProcessIdToSessionId(targetId, &targetSession) ||
        !ProcessIdToSessionId(GetCurrentProcessId(), &mySession) || mySession != parentSession || mySession != targetSession) return 4;

    const std::wstring nonce(argv[1]);
    const std::wstring channel = L"\\\\.\\pipe\\Nexalyt-Gaming-" + nonce;
    Handle control(OpenPipe(channel + L"-control", GENERIC_READ, parentId));
    Handle output(OpenPipe(channel + L"-frames", GENERIC_WRITE, parentId));
    Handle error(OpenPipe(channel + L"-status", GENERIC_WRITE, parentId));
    if (!control.valid() || !output.valid() || !error.valid()) return 5;
    const auto connected = GetTickCount64();
    for (;;) {
        DWORD available = 0;
        if (WaitForSingleObject(parent.get(), 50) != WAIT_TIMEOUT || GetTickCount64() - connected > 7500 ||
            !PeekNamedPipe(control.get(), nullptr, 0, nullptr, &available, nullptr)) return 6;
        if (available > 0) break;
    }
    char ready = 0;
    DWORD received = 0;
    if (!ReadFile(control.get(), &ready, 1, &received, nullptr) || received != 1 || ready != 'G' ||
        !CheckIdentity(target.get(), targetTime)) return 6;

    SECURITY_ATTRIBUTES attributes{sizeof(SECURITY_ATTRIBUTES), nullptr, TRUE};
    Handle zero(CreateFileW(L"NUL", GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
        &attributes, OPEN_EXISTING, 0, nullptr));
    Handle childOutput(InheritableCopy(output.get())), childError(InheritableCopy(error.get()));
    if (!zero.valid() || !childOutput.valid() || !childError.valid()) return 5;

    const std::wstring executable = root + kCollector;
    Handle binary(CreateFileW(executable.c_str(), GENERIC_READ | READ_CONTROL, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr));
    if (!binary.valid() || !Protected(binary.get()) || !CollectorMatches(binary.get(), executable)) return 7;
    const std::wstring session = L"Nexalyt-Gaming-" + nonce;
    PROCESS_INFORMATION capture{};
    const std::wstring arguments = L"--process_id " + std::to_wstring(targetPid) + L" --session_name " + session +
        L" --output_stdout --no_console_stats --no_track_input" + (gpuTiming ? L"" : L" --no_track_gpu") +
        L" --track_frame_type --track_etw_status --qpc_time"
        L" --set_circular_buffer_size 4096 --v2_metrics --terminate_on_proc_exit";
    if (!Start(executable, arguments, zero.get(), childOutput.get(), childError.get(), capture)) return 7;
    Handle child(capture.hProcess), thread(capture.hThread);
    // Own the duration deadline so ETW is queried before PresentMon tears down its session.
    const auto started = GetTickCount64();
    for (;;) {
        const auto wait = WaitForSingleObject(child.get(), 75);
        if (wait == WAIT_OBJECT_0) return CheckCaptureExit(child.get(), session);
        DWORD available = 0;
        if (wait != WAIT_TIMEOUT || WaitForSingleObject(parent.get(), 0) != WAIT_TIMEOUT ||
            !PeekNamedPipe(control.get(), nullptr, 0, nullptr, &available, nullptr) || available != 0 ||
            (seconds != 0 && GetTickCount64() - started >= seconds * 1000)) break;
    }

    EVENT_TRACE_PROPERTIES beforeStop{};
    const bool sawCounters = ControlOwnedSession(session, EVENT_TRACE_CONTROL_QUERY, &beforeStop) == ERROR_SUCCESS;
    const auto shutdownStarted = GetTickCount64();
    do {
        RequestPresentMonShutdown(capture);
        if (WaitForSingleObject(child.get(), 200) == WAIT_OBJECT_0) {
            const auto exit = CheckCaptureExit(child.get(), session);
            if (exit == 0 && sawCounters) ReportPreStopEtw(error.get(), beforeStop);
            return exit;
        }
    } while (GetTickCount64() - shutdownStarted < 5000);

    // Terminate only the owned handle. Stop the unique ETW session after the process
    // exits so a late-starting child cannot create it again after cleanup.
    TerminateProcess(child.get(), kCleanupUnconfirmed);
    if (WaitForSingleObject(child.get(), 1500) == WAIT_OBJECT_0) {
        ControlOwnedSession(session, EVENT_TRACE_CONTROL_STOP);
    }
    return kCleanupUnconfirmed;
}
