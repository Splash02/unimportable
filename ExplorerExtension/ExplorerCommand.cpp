#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <wrl.h>
#include <string>
#include <string_view>
#include <memory>

using namespace Microsoft::WRL;

extern "C" IMAGE_DOS_HEADER __ImageBase;

class __declspec(uuid("831F5068-9FFE-48A7-A47A-5A2FD64BA5D9")) ImportCommand final
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand>
{
    static bool IsArchive(std::wstring_view path)
    {
        for (std::wstring_view suffix : {L".zip", L".rar", L".7z", L".tar", L".tar.gz", L".tgz"})
        {
            if (path.size() >= suffix.size() && CompareStringOrdinal(path.data() + path.size() - suffix.size(),
                -1, suffix.data(), -1, TRUE) == CSTR_EQUAL)
                return true;
        }
        return false;
    }

    static HRESULT Selection(IShellItemArray* items, std::wstring* arguments)
    {
        DWORD count = 0;
        if (!items || FAILED(items->GetCount(&count)) || !count)
            return E_INVALIDARG;

        bool archive = false;
        for (DWORD i = 0; i < count; ++i)
        {
            ComPtr<IShellItem> item;
            PWSTR raw = nullptr;
            if (FAILED(items->GetItemAt(i, &item)) || FAILED(item->GetDisplayName(SIGDN_FILESYSPATH, &raw)))
                return E_INVALIDARG;

            std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> path(raw, CoTaskMemFree);
            if (IsArchive(raw))
            {
                archive = true;
                if (!arguments)
                    return S_OK;
            }

            if (arguments)
            {
                arguments->append(L" \"").append(raw).append(L"\"");
                if (arguments->size() >= 32767)
                    return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
            }
        }
        return archive ? S_OK : E_INVALIDARG;
    }

    static HRESULT Executable(std::wstring& result)
    {
        wchar_t path[32768];
        DWORD length = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), path, ARRAYSIZE(path));
        if (!length || length >= ARRAYSIZE(path))
            return HRESULT_FROM_WIN32(GetLastError());
        result.assign(path, length);
        result.resize(result.find_last_of(L'\\') + 1);
        result.append(L"unimportable.exe");
        return S_OK;
    }

public:
    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* title) override
    {
        return SHStrDupW(L"Add to UNBEATABLE", title);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override try
    {
        std::wstring path;
        HRESULT hr = Executable(path);
        return FAILED(hr) ? hr : SHStrDupW(path.append(L",0").c_str(), icon);
    }
    catch (...) { return E_OUTOFMEMORY; }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override
    {
        *tip = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP GetCanonicalName(GUID* id) override
    {
        *id = __uuidof(ImportCommand);
        return S_OK;
    }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        *state = SUCCEEDED(Selection(items, nullptr)) ? ECS_ENABLED : ECS_HIDDEN;
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override try
    {
        std::wstring path;
        HRESULT hr = Executable(path);
        if (FAILED(hr))
            return hr;
        std::wstring command = L"\"" + path + L"\" --import";
        hr = Selection(items, &command);
        if (FAILED(hr))
            return hr;
        STARTUPINFOW startup = {};
        startup.cb = sizeof(startup);
        PROCESS_INFORMATION process = {};
        if (!CreateProcessW(path.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &startup, &process))
            return HRESULT_FROM_WIN32(GetLastError());
        CloseHandle(process.hThread);
        CloseHandle(process.hProcess);
        return S_OK;
    }
    catch (...) { return E_OUTOFMEMORY; }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        *flags = ECF_DEFAULT;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
    {
        *commands = nullptr;
        return E_NOTIMPL;
    }
};

CoCreatableClass(ImportCommand);

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** object)
{
    return Module<InProc>::GetModule().GetClassObject(clsid, iid, object);
}

STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().Terminate() ? S_OK : S_FALSE;
}
