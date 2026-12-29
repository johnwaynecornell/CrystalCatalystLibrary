#include <cstring>
#include <cstdint>
#include <vector>
#include <ShlObj_core.h>
#include <iostream>
#include <sstream>
#include <wingdi.h>
#include "CrystalWindow_Windows.h"
#include "Clipboard_Windows.h"
#include "SimpleDataObject.h"

using namespace JWCEssentials;

namespace NewAge {

static bool DibToBmpStream(const void* dibData, size_t dibSize, std::vector<uint8_t>& bmpOut) {
    if (!dibData || dibSize < sizeof(DWORD)) return false;

    const uint8_t* pDib = static_cast<const uint8_t*>(dibData);

    // If it already has a BITMAPFILEHEADER (starts with 'BM' and size > 14)
    if (dibSize >= sizeof(BITMAPFILEHEADER) && pDib[0] == 'B' && pDib[1] == 'M') {
        bmpOut.assign(pDib, pDib + dibSize);
        return true;
    }

    DWORD headerSize = *reinterpret_cast<const DWORD*>(pDib);
    if (headerSize > dibSize) return false;

    DWORD offsetInDib = headerSize;

    if (headerSize == sizeof(BITMAPINFOHEADER)) { // 40 bytes
        const BITMAPINFOHEADER* bih = reinterpret_cast<const BITMAPINFOHEADER*>(pDib);
        DWORD clrUsed = bih->biClrUsed;
        if (clrUsed == 0 && bih->biBitCount <= 8 && bih->biBitCount > 0) {
            clrUsed = (1U << bih->biBitCount);
        }
        DWORD clrSize = clrUsed * sizeof(RGBQUAD);
        if (bih->biCompression == BI_BITFIELDS && bih->biClrUsed == 0) {
            clrSize = 3 * sizeof(DWORD);
        }
        offsetInDib = sizeof(BITMAPINFOHEADER) + clrSize;
    } else if (headerSize == sizeof(BITMAPV5HEADER)) { // 124 bytes
        const BITMAPV5HEADER* bV5 = reinterpret_cast<const BITMAPV5HEADER*>(pDib);
        DWORD clrUsed = bV5->bV5ClrUsed;
        if (clrUsed == 0 && bV5->bV5BitCount <= 8 && bV5->bV5BitCount > 0) {
            clrUsed = (1U << bV5->bV5BitCount);
        }
        offsetInDib = sizeof(BITMAPV5HEADER) + clrUsed * sizeof(RGBQUAD);
    } else if (headerSize == sizeof(BITMAPV4HEADER)) { // 108 bytes
        const BITMAPV4HEADER* bV4 = reinterpret_cast<const BITMAPV4HEADER*>(pDib);
        DWORD clrUsed = bV4->bV4ClrUsed;
        if (clrUsed == 0 && bV4->bV4BitCount <= 8 && bV4->bV4BitCount > 0) {
            clrUsed = (1U << bV4->bV4BitCount);
        }
        offsetInDib = sizeof(BITMAPV4HEADER) + clrUsed * sizeof(RGBQUAD);
    } else if (headerSize == sizeof(BITMAPCOREHEADER)) { // 12 bytes
        const BITMAPCOREHEADER* bch = reinterpret_cast<const BITMAPCOREHEADER*>(pDib);
        DWORD clrUsed = (bch->bcBitCount <= 8 && bch->bcBitCount > 0) ? (1U << bch->bcBitCount) : 0;
        offsetInDib = sizeof(BITMAPCOREHEADER) + clrUsed * sizeof(RGBTRIPLE);
    }

    if (offsetInDib > dibSize) {
        offsetInDib = headerSize;
    }

    BITMAPFILEHEADER bfh = {};
    bfh.bfType = 0x4D42; // "BM"
    bfh.bfSize = static_cast<DWORD>(sizeof(BITMAPFILEHEADER) + dibSize);
    bfh.bfReserved1 = 0;
    bfh.bfReserved2 = 0;
    bfh.bfOffBits = static_cast<DWORD>(sizeof(BITMAPFILEHEADER) + offsetInDib);

    bmpOut.resize(sizeof(BITMAPFILEHEADER) + dibSize);
    memcpy(bmpOut.data(), &bfh, sizeof(BITMAPFILEHEADER));
    memcpy(bmpOut.data() + sizeof(BITMAPFILEHEADER), pDib, dibSize);
    return true;
}

static void BmpStreamToDib(const void* bmpData, size_t bmpSize, const void*& dibOut, size_t& dibSizeOut) {
    if (!bmpData || bmpSize == 0) {
        dibOut = nullptr;
        dibSizeOut = 0;
        return;
    }
    const uint8_t* p = static_cast<const uint8_t*>(bmpData);
    if (bmpSize >= sizeof(BITMAPFILEHEADER) && p[0] == 'B' && p[1] == 'M') {
        dibOut = p + sizeof(BITMAPFILEHEADER);
        dibSizeOut = bmpSize - sizeof(BITMAPFILEHEADER);
    } else {
        dibOut = bmpData;
        dibSizeOut = bmpSize;
    }
}

static bool IsCfHtml(const char* data, size_t size) {
    if (!data || size < 8) return false;
    return (_strnicmp(data, "Version:", 8) == 0);
}

static std::string WrapInCfHtml(const char* htmlFragment, size_t fragmentSize) {
    if (!htmlFragment || fragmentSize == 0) return "";
    if (IsCfHtml(htmlFragment, fragmentSize)) {
        return std::string(htmlFragment, fragmentSize);
    }

    const char* prefix = "<html>\r\n<body>\r\n<!--StartFragment-->";
    const char* suffix = "<!--EndFragment-->\r\n</body>\r\n</html>";

    size_t prefixLen = strlen(prefix);
    size_t suffixLen = strlen(suffix);

    char dummyHeader[128];
    int headerLen = snprintf(dummyHeader, sizeof(dummyHeader),
        "Version:0.9\r\nStartHTML:%010d\r\nEndHTML:%010d\r\nStartFragment:%010d\r\nEndFragment:%010d\r\n",
        0, 0, 0, 0);

    size_t startHtml = (size_t)headerLen;
    size_t startFrag = (size_t)headerLen + prefixLen;
    size_t endFrag = startFrag + fragmentSize;
    size_t endHtml = endFrag + suffixLen;

    char header[128];
    snprintf(header, sizeof(header),
        "Version:0.9\r\nStartHTML:%010zu\r\nEndHTML:%010zu\r\nStartFragment:%010zu\r\nEndFragment:%010zu\r\n",
        startHtml, endHtml, startFrag, endFrag);

    std::string result;
    result.reserve(headerLen + prefixLen + fragmentSize + suffixLen);
    result.append(header);
    result.append(prefix);
    result.append(htmlFragment, fragmentSize);
    result.append(suffix);
    return result;
}

static bool UnwrapCfHtml(const char* data, size_t size, const char*& outFragment, size_t& outSize) {
    if (!data || size == 0) {
        outFragment = nullptr;
        outSize = 0;
        return false;
    }
    if (!IsCfHtml(data, size)) {
        outFragment = data;
        outSize = size;
        return true;
    }

    std::string text(data, size);

    auto findOffset = [&](const char* field) -> long long {
        size_t pos = text.find(field);
        if (pos == std::string::npos) return -1;
        pos += strlen(field);
        while (pos < text.size() && (text[pos] == ' ' || text[pos] == '\t')) pos++;
        char* endPtr = nullptr;
        long long val = strtoll(text.c_str() + pos, &endPtr, 10);
        return val;
    };

    long long startFrag = findOffset("StartFragment:");
    long long endFrag = findOffset("EndFragment:");

    if (startFrag >= 0 && endFrag > startFrag && (size_t)endFrag <= size) {
        outFragment = data + startFrag;
        outSize = (size_t)(endFrag - startFrag);
        return true;
    }

    long long startHtml = findOffset("StartHTML:");
    long long endHtml = findOffset("EndHTML:");

    if (startHtml >= 0 && endHtml > startHtml && (size_t)endHtml <= size) {
        outFragment = data + startHtml;
        outSize = (size_t)(endHtml - startHtml);
        return true;
    }

    const char* startMarker = "<!--StartFragment-->";
    const char* endMarker = "<!--EndFragment-->";
    size_t startPos = text.find(startMarker);
    size_t endPos = text.find(endMarker);
    if (startPos != std::string::npos && endPos != std::string::npos && endPos > startPos) {
        startPos += strlen(startMarker);
        outFragment = data + startPos;
        outSize = endPos - startPos;
        return true;
    }

    outFragment = data;
    outSize = size;
    return true;
}

FormatEtcEnumerator::FormatEtcEnumerator(FORMATETC *fmt, int32_t count)
        : m_refs(1), m_count(count), m_index(0) {
    m_fmt = new FORMATETC[count];
    for (int32_t i = 0; i < count; ++i) {
        m_fmt[i] = fmt[i];
    }
}

FormatEtcEnumerator::~FormatEtcEnumerator() {
    delete[] m_fmt;
}

HRESULT FormatEtcEnumerator::QueryInterface(REFIID riid, P_OUT(P_INSTANCE(void))ppv) {
    if (riid == IID_IUnknown || riid == IID_IEnumFORMATETC) {
        *ppv = static_cast<IEnumFORMATETC *>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

ULONG FormatEtcEnumerator::AddRef() {
    return InterlockedIncrement(&m_refs);
}

ULONG FormatEtcEnumerator::Release() {
    ULONG refs = InterlockedDecrement(&m_refs);
    if (refs == 0) delete this;
    return refs;
}

HRESULT FormatEtcEnumerator::Next(ULONG celt, FORMATETC *rgelt, ULONG *pceltFetched) {
    ULONG fetched = 0;
    while (m_index < m_count && fetched < celt) {
        rgelt[fetched] = m_fmt[m_index];
        ++m_index;
        ++fetched;
    }
    if (pceltFetched) {
        *pceltFetched = fetched;
    }
    return (fetched == celt) ? S_OK : S_FALSE;
}

HRESULT FormatEtcEnumerator::Skip(ULONG celt) {
    if (m_index + celt < m_count) {
        m_index += celt;
        return S_OK;
    }
    return S_FALSE;
}

HRESULT FormatEtcEnumerator::Reset() {
    m_index = 0;
    return S_OK;
}

HRESULT FormatEtcEnumerator::Clone(IEnumFORMATETC **ppEnum) {
    FormatEtcEnumerator *clone = new FormatEtcEnumerator(m_fmt, m_count);
    clone->m_index = m_index;
    clone->AddRef();
    *ppEnum = clone;
    return S_OK;
}

SimpleDataObject::SimpleDataObject(P_INSTANCE(DataInterchange) dataInterchange, FORMATETC *fmt, int32_t count,
                                   P_INSTANCE(WindowHandle)handle)
        : m_refs(1), m_count(count), m_handle(handle) {
    this->dataInterchange = dataInterchange;

    m_fmt = new FORMATETC[count];
    for (int32_t i = 0; i < count; ++i) {
        m_fmt[i] = fmt[i];
    }
}

SimpleDataObject::~SimpleDataObject() {
    delete[] m_fmt;
}

HRESULT SimpleDataObject::QueryInterface(REFIID riid, P_OUT(P_INSTANCE(void))ppv) {
    if (riid == IID_IUnknown || riid == IID_IDataObject) {
        *ppv = static_cast<IDataObject *>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

ULONG SimpleDataObject::AddRef() {
    return InterlockedIncrement(&m_refs);
}

ULONG SimpleDataObject::Release() {
    ULONG refs = InterlockedDecrement(&m_refs);
    if (refs == 0) delete this;
    return refs;
}

// Registered formats whose clipboard representation is a NUL-terminated byte string.
// Standard registered markup retains its historical native names and NUL
// termination. Arbitrary MIME byte formats use a length-framed native name:
// GlobalSize can exceed the requested allocation, so padding is not data.
static constexpr char bytePrefix[] = "CrystalCatalyst.Bytes.v1:";

static bool PortableMime(const std::string& mime)
{
    if (mime.size() < 3 || mime.size() > 200 || mime.front() == '/' || mime.back() == '/') return false;
    unsigned slashes = 0;
    for (char c : mime) {
        if (c == '/') { ++slashes; continue; }
        if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ||
            std::strchr("!#$&^_.+-", c))) return false;
    }
    return slashes == 1;
}

static bool TextMime(const std::string& mime)
{
    return mime.compare(0, 5, "text/") == 0 || mime == "application/json" ||
        mime == "application/rtf" || mime == "image/svg+xml" ||
        (mime.size() > 5 && mime.compare(mime.size() - 5, 5, "+json") == 0) ||
        (mime.size() > 4 && mime.compare(mime.size() - 4, 4, "+xml") == 0);
}

static UINT ClipboardMarkupFormat(const std::string& mime)
{
    if (!PortableMime(mime)) return 0;
    if (mime == "text/rtf") return RegisterClipboardFormatA("Rich Text Format");
    return RegisterClipboardFormatA((TextMime(mime) ? mime : bytePrefix + mime).c_str());
}

// Reverse lookup only: discovery never registers external or unused names.
static std::string ClipboardMarkupMime(UINT format)
{
    char name[256] = {};
    if (!GetClipboardFormatNameA(format, name, sizeof(name))) return {};
    std::string native(name);
    if (native == "Rich Text Format") return "text/rtf";
    if (native.compare(0, sizeof(bytePrefix) - 1, bytePrefix) == 0)
        native.erase(0, sizeof(bytePrefix) - 1);
    return PortableMime(native) ? native : std::string{};
}

HGLOBAL DataInterchange_MakeHGLOBAl(P_INSTANCE(DataInterchange) dataInterchange, utf8_string_struct format, UINT *cfFormat)
{
    if (!dataInterchange) return nullptr;
    P_INSTANCE(void)data_ptr = nullptr;
    size_t size = 0;

    std::string f = format.c_str ? format.c_str : "";

    if (cfFormat != nullptr) {

        if (f == "text/plain") {
            *cfFormat = CF_UNICODETEXT;
        } else if (f == "text/html") {
            *cfFormat = RegisterClipboardFormat(CFSTR_HTML);
        } else if (f == "text/file-uri") {
            *cfFormat = CF_HDROP;
        } else if (f == "image/png") {
            *cfFormat = RegisterClipboardFormatA("PNG");
        } else if (f == "image/bmp") {
            *cfFormat = CF_DIB;
        } else if (!(*cfFormat = ClipboardMarkupFormat(f))) {
            return nullptr;
        }
    }

    if (dataInterchange->provide_chosen) {
        dataInterchange->selected_format = nullptr;
        dataInterchange->provide_chosen(dataInterchange, format);
    }
    // Never pack stale data or change the requested native format after provision.
    utf8_string_struct suppliedFormat;
    DataInterchange_SelectionReveal(dataInterchange, &suppliedFormat, &data_ptr, &size);

    if (!suppliedFormat.c_str || f != suppliedFormat.c_str || !data_ptr) {
        return nullptr;
    }

    HGLOBAL hGlobal = nullptr;

    if (strcmp(format, "text/plain") == 0) {
        std::string utf8_text((char *) data_ptr, size);
        if (!utf8_text.empty() && utf8_text.back() == '\0') {
            utf8_text.pop_back();
        }
        int32_t len = MultiByteToWideChar(CP_UTF8, 0, utf8_text.c_str(), (int)utf8_text.length(), nullptr, 0);
        hGlobal = GlobalAlloc(GMEM_MOVEABLE, (len + 1) * sizeof(WCHAR));
        if (hGlobal) {
            LPWSTR lpszText = (LPWSTR) GlobalLock(hGlobal);
            if (lpszText) {
                MultiByteToWideChar(CP_UTF8, 0, utf8_text.c_str(), (int)utf8_text.length(), lpszText, len);
                lpszText[len] = 0; // Ensure null terminator
                GlobalUnlock(hGlobal);
            }
        }
    } else if (strcmp(format, "text/html") == 0) {
        size_t actual_size = size;
        const char* pText = (const char*)data_ptr;
        if (actual_size > 0 && pText[actual_size - 1] == '\0') {
            actual_size--;
        }
        std::string cfHtml = WrapInCfHtml(pText, actual_size);
        hGlobal = GlobalAlloc(GMEM_MOVEABLE, cfHtml.length() + 1);
        if (hGlobal) {
            char* lpszText = (char*)GlobalLock(hGlobal);
            if (lpszText) {
                memcpy(lpszText, cfHtml.c_str(), cfHtml.length());
                lpszText[cfHtml.length()] = 0;
                GlobalUnlock(hGlobal);
            }
        }
    } else if (PortableMime(f) && f != "image/png" && f != "image/bmp" && f != "text/file-uri") {
        const bool text = TextMime(f);
        const size_t overhead = text ? 1 : sizeof(uint64_t);
        if (size > SIZE_MAX - overhead) return nullptr;
        hGlobal = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, size + overhead);
        if (hGlobal) {
            if (void* target = GlobalLock(hGlobal)) {
                if (text) {
                    memcpy(target, data_ptr, size);
                } else {
                    const uint64_t length = size;
                    memcpy(target, &length, sizeof(length));
                    memcpy(static_cast<char*>(target) + sizeof(length), data_ptr, size);
                }
                GlobalUnlock(hGlobal);
            } else {
                GlobalFree(hGlobal);
                hGlobal = nullptr;
            }
        }
    } else if (strcmp(format, "image/png") == 0) {
        hGlobal = GlobalAlloc(GMEM_MOVEABLE, size);
        if (hGlobal) {
            void* lpszData = GlobalLock(hGlobal);
            if (lpszData) {
                memcpy(lpszData, data_ptr, size);
                GlobalUnlock(hGlobal);
            }
        }
    } else if (strcmp(format, "image/bmp") == 0) {
        const void* dibSrc = nullptr;
        size_t dibSize = 0;
        BmpStreamToDib(data_ptr, size, dibSrc, dibSize);
        if (dibSrc && dibSize > 0) {
            hGlobal = GlobalAlloc(GMEM_MOVEABLE, dibSize);
            if (hGlobal) {
                void* lpszData = GlobalLock(hGlobal);
                if (lpszData) {
                    memcpy(lpszData, dibSrc, dibSize);
                    GlobalUnlock(hGlobal);
                }
            }
        }
    } else if (strcmp(format, "text/file-uri") == 0) {
        // text/file-uri is the semantic format; its payload is UTF-8 local
        // paths, one per line. CF_HDROP requires UTF-16 paths, not URI/text bytes.
        std::string paths((char*)data_ptr, size);
        std::istringstream lines(paths);
        std::vector<std::wstring> files;
        std::string path;
        while (std::getline(lines, path)) {
            if (!path.empty() && path.back() == '\r') path.pop_back();
            if (path.empty()) continue;
            if (path.find('\0') != std::string::npos) return nullptr;
            int len = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS,
                                         path.data(), (int)path.size(), nullptr, 0);
            if (len <= 0) return nullptr;
            std::wstring wide(len, L'\0');
            if (!MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS,
                                    path.data(), (int)path.size(), wide.data(), len)) return nullptr;
            files.push_back(std::move(wide));
        }
        if (files.empty()) return nullptr;

        // Calculate size of the global memory block
        size_t total_size = sizeof(DROPFILES);
        for (const auto &file: files) {
            total_size += (file.length() + 1) * sizeof(WCHAR);
        }
        total_size += sizeof(WCHAR); // Extra double null terminator

        // Allocate global memory block
        hGlobal = GlobalAlloc(GMEM_MOVEABLE, total_size);
        if (hGlobal) {
            DROPFILES *pDropFiles = (DROPFILES *) GlobalLock(hGlobal);
            if (!pDropFiles) {
                GlobalFree(hGlobal);
                return nullptr;
            }
            pDropFiles->pFiles = sizeof(DROPFILES);
            pDropFiles->pt.x = 0;
            pDropFiles->pt.y = 0;
            pDropFiles->fNC = FALSE;
            pDropFiles->fWide = TRUE;

            // Copy file paths to the global memory block
            LPWSTR pwsz = (LPWSTR) ((LPBYTE) pDropFiles + sizeof(DROPFILES));
            LPWSTR cur = pwsz;

            for (const auto &file: files) {
                memcpy(cur, file.c_str(), (file.length() + 1) * sizeof(WCHAR));
                cur += file.length() + 1;
            }
            *cur = L'\0'; // Extra double null terminator

            GlobalUnlock(hGlobal);
        }
    }

    return hGlobal;
}

HRESULT SimpleDataObject::GetData(FORMATETC *pFormatEtc, STGMEDIUM *pMedium) {
    utf8_string_struct format = nullptr;
    P_INSTANCE(void)data_ptr = nullptr;
    size_t size = 0;

    if (QueryGetData(pFormatEtc) != S_OK) return DV_E_FORMATETC;
    const auto registeredMime = ClipboardMarkupMime(pFormatEtc->cfFormat);
    if (pFormatEtc->cfFormat == CF_UNICODETEXT) {
        format = "text/plain";
    } else if (pFormatEtc->cfFormat == RegisterClipboardFormat(CFSTR_HTML)) {
        format = "text/html";
    } else if (pFormatEtc->cfFormat == CF_HDROP) {
        format = "text/file-uri";
    } else if (pFormatEtc->cfFormat == RegisterClipboardFormatA("PNG")) {
        format = "image/png";
    } else if (pFormatEtc->cfFormat == CF_DIB || pFormatEtc->cfFormat == CF_DIBV5) {
        format = "image/bmp";
    } else if (!registeredMime.empty()) {
        format = registeredMime.c_str();
    } else {
        return DV_E_FORMATETC;
    }

    pMedium->tymed = TYMED_HGLOBAL;
    pMedium->hGlobal = DataInterchange_MakeHGLOBAl(dataInterchange, format, nullptr);
    if (!pMedium->hGlobal) return E_FAIL;

    pMedium->pUnkForRelease = nullptr;

    return S_OK;

    //return DV_E_FORMATETC;
}

HRESULT SimpleDataObject::GetDataHere(FORMATETC *pFormatEtc, STGMEDIUM *pMedium) {
    return E_NOTIMPL;
}

HRESULT SimpleDataObject::QueryGetData(FORMATETC *pFormatEtc) {
    for (int32_t i = 0; i < m_count; ++i) {
        if ((pFormatEtc->tymed & m_fmt[i].tymed) &&
            pFormatEtc->cfFormat == m_fmt[i].cfFormat &&
            pFormatEtc->dwAspect == m_fmt[i].dwAspect) {
            return S_OK;
        }
    }
    return DV_E_FORMATETC;
}

HRESULT SimpleDataObject::GetCanonicalFormatEtc(FORMATETC *pFormatEtc, FORMATETC *pFormatEtcOut) {
    return E_NOTIMPL;
}

HRESULT SimpleDataObject::SetData(FORMATETC *pFormatEtc, STGMEDIUM *pMedium, BOOL fRelease) {
    return E_NOTIMPL;
}

HRESULT SimpleDataObject::EnumFormatEtc(DWORD dwDirection, IEnumFORMATETC **ppEnumFormatEtc) {
    if (dwDirection == DATADIR_GET) {
        *ppEnumFormatEtc = new FormatEtcEnumerator(m_fmt, m_count);
        return S_OK;
    }
    return E_NOTIMPL;
}

HRESULT SimpleDataObject::DAdvise(FORMATETC *pFormatEtc, DWORD advf, IAdviseSink *pAdvSink, DWORD *pdwConnection) {
    return E_NOTIMPL;
}

HRESULT SimpleDataObject::DUnadvise(DWORD dwConnection) {
    return E_NOTIMPL;
}

HRESULT SimpleDataObject::EnumDAdvise(IEnumSTATDATA **ppEnumAdvise) {
    return E_NOTIMPL;}

HRESULT CreateDataObject(P_INSTANCE(DataInterchange)dta, FORMATETC *fmt, int32_t count, P_INSTANCE(WindowHandle)handle,
                         IDataObject **ppDataObject) {
    *ppDataObject = new SimpleDataObject(dta, fmt, count, handle);
    return (*ppDataObject) ? S_OK : E_OUTOFMEMORY;
}

void DataInterchange_CreateContext(P_INSTANCE(DataInterchange) data)
{
    if (!data) return;

    if (data->selected_format.c_str && !DataInterchange_FormatExists(data, data->selected_format)) {
        DataInterchange_FormatAdd(data, data->selected_format);
    }

    IDataObject* pDataObject = nullptr;
    SingleLink_Node<FORMATETC> head = {};
    SingleLink_Node<FORMATETC>* current = &head;

    int32_t n_Format = 0;

    for (P_INSTANCE(DragDropData::Node)  n = data->data_head.next; n != nullptr; n = n->next) {
        if (strcmp(n->type, "text/plain") == 0) {
            current = current->next = new SingleLink_Node<FORMATETC>();
            memset(&current->value, 0, sizeof(current->value));

            current->value.cfFormat = CF_UNICODETEXT;
            current->value.ptd = nullptr;
            current->value.dwAspect = DVASPECT_CONTENT;
            current->value.lindex = -1;
            current->value.tymed = TYMED_HGLOBAL;

            n_Format++;
        } else if (strcmp(n->type, "text/html") == 0) {
            current = current->next = new SingleLink_Node<FORMATETC>();
            memset(&current->value, 0, sizeof(current->value));

            current->value.cfFormat = RegisterClipboardFormat(CFSTR_HTML);
            current->value.ptd = nullptr;
            current->value.dwAspect = DVASPECT_CONTENT;
            current->value.lindex = -1;
            current->value.tymed = TYMED_HGLOBAL;

            n_Format++;
        } else if (strcmp(n->type, "text/file-uri") == 0) {
            current = current->next = new SingleLink_Node<FORMATETC>();
            memset(&current->value, 0, sizeof(current->value));

            current->value.cfFormat = CF_HDROP;
            current->value.ptd = nullptr;
            current->value.dwAspect = DVASPECT_CONTENT;
            current->value.lindex = -1;
            current->value.tymed = TYMED_HGLOBAL;

            n_Format++;
        } else if (strcmp(n->type, "image/png") == 0) {
            current = current->next = new SingleLink_Node<FORMATETC>();
            memset(&current->value, 0, sizeof(current->value));

            current->value.cfFormat = RegisterClipboardFormatA("PNG");
            current->value.ptd = nullptr;
            current->value.dwAspect = DVASPECT_CONTENT;
            current->value.lindex = -1;
            current->value.tymed = TYMED_HGLOBAL;

            n_Format++;
        } else if (strcmp(n->type, "image/bmp") == 0) {
            current = current->next = new SingleLink_Node<FORMATETC>();
            memset(&current->value, 0, sizeof(current->value));

            current->value.cfFormat = CF_DIB;
            current->value.ptd = nullptr;
            current->value.dwAspect = DVASPECT_CONTENT;
            current->value.lindex = -1;
            current->value.tymed = TYMED_HGLOBAL;

            n_Format++;
        } else if (UINT format = ClipboardMarkupFormat(n->type.c_str)) {
            current = current->next = new SingleLink_Node<FORMATETC>();
            current->value = { static_cast<CLIPFORMAT>(format), nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
            n_Format++;
        }
    }

    if (n_Format != 0) {
        FORMATETC *fmt = new FORMATETC[n_Format];

        SingleLink_Node<FORMATETC> *n;

        int32_t I = 0;
        for (SingleLink_Node<FORMATETC> *i = head.next; i != nullptr; i = n) {
            n = i->next;
            fmt[I++] = i->value;
            delete i;
        }

        HRESULT hr = CreateDataObject(data, fmt, n_Format, data->m_handle, &pDataObject);
        if (FAILED(hr)) {
            std::stringstream ss;
            ss << mod_header() << " CreateDataObject failed. HRESULT: " << std::hex << hr;
            handleDataInterchangeError(data ? data->m_handle : nullptr, data, ss.str());
        }
        data->context = pDataObject;
    }
}

HRESULT DataInterchange_ReadFormats(P_INSTANCE(DataInterchange) data, IDataObject * pDataObject)
{
    if (!data) return E_POINTER;

    if (pDataObject) {
        IEnumFORMATETC *E = nullptr;
        HRESULT hr = pDataObject->EnumFormatEtc(DATADIR_GET, &E);
        if (SUCCEEDED(hr) && E) {
            ULONG fetched = 0;
            FORMATETC fmt;
            char name[1024];
            UINT cf_png = RegisterClipboardFormatA("PNG");
            UINT cf_html = RegisterClipboardFormat(CFSTR_HTML);

            do {
                fetched = 0;
                hr = E->Next(1, &fmt, &fetched);
                if (fetched > 0) {
                    utf8_string_struct my_type = nullptr;

                    if (fmt.cfFormat == CF_UNICODETEXT || fmt.cfFormat == CF_TEXT) my_type = "text/plain";
                    else if (fmt.cfFormat == cf_html) my_type = "text/html";
                    else if (fmt.cfFormat == CF_HDROP) my_type = "text/file-uri";
                    else if (fmt.cfFormat == cf_png) my_type = "image/png";
                    else if (fmt.cfFormat == CF_DIB || fmt.cfFormat == CF_DIBV5) my_type = "image/bmp";
                    const auto registeredMime = ClipboardMarkupMime(fmt.cfFormat);
                    if (my_type == nullptr && !registeredMime.empty() && (fmt.tymed & TYMED_HGLOBAL))
                        my_type = registeredMime.c_str();

                    name[0] = 0;
                    if (GetClipboardFormatNameA(fmt.cfFormat, name, 1023) > 0) {
                        name[1023] = 0;
                    }

                    std::string my_t = (my_type == nullptr) ? "nullptr" : (std::string)"\"" + my_type.c_str + "\"";
                    {
                        std::ostringstream oss;
                        oss << mod_header() << "\ttype:" << my_t << "\tformat:" << fmt.cfFormat << "\tName:\"" << name << "\"";
                        Application_DiagnosticMessage(oss.str().c_str());
                    }

                    if (my_type != nullptr) {
                        if (!DataInterchange_FormatExists(data, my_type)) {
                            DataInterchange_FormatAdd(data, my_type);
                        }
                    }
                }
            } while (fetched > 0);

            E->Release();
        }
    }

    // Direct format queries via IDataObject QueryGetData for standard supported formats
    if (pDataObject) {
        if (!DataInterchange_FormatExists(data, "text/file-uri")) {
            FORMATETC fmt_hdrop = { CF_HDROP, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
            if (pDataObject->QueryGetData(&fmt_hdrop) == S_OK) {
                DataInterchange_FormatAdd(data, "text/file-uri");
            }
        }
        if (!DataInterchange_FormatExists(data, "text/plain")) {
            FORMATETC fmt_text = { CF_UNICODETEXT, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
            if (pDataObject->QueryGetData(&fmt_text) == S_OK) {
                DataInterchange_FormatAdd(data, "text/plain");
            }
        }
        if (!DataInterchange_FormatExists(data, "text/html")) {
            FORMATETC fmt_html = { (CLIPFORMAT)RegisterClipboardFormat(CFSTR_HTML), nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
            if (pDataObject->QueryGetData(&fmt_html) == S_OK) {
                DataInterchange_FormatAdd(data, "text/html");
            }
        }
        if (!DataInterchange_FormatExists(data, "image/png")) {
            FORMATETC fmt_png = { (CLIPFORMAT)RegisterClipboardFormatA("PNG"), nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
            if (pDataObject->QueryGetData(&fmt_png) == S_OK) {
                DataInterchange_FormatAdd(data, "image/png");
            }
        }
        if (!DataInterchange_FormatExists(data, "image/bmp")) {
            FORMATETC fmt_dib = { CF_DIB, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
            if (pDataObject->QueryGetData(&fmt_dib) == S_OK) {
                DataInterchange_FormatAdd(data, "image/bmp");
            } else {
                FORMATETC fmt_dibv5 = { CF_DIBV5, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
                if (pDataObject->QueryGetData(&fmt_dibv5) == S_OK) {
                    DataInterchange_FormatAdd(data, "image/bmp");
                }
            }
        }
    }

    // Clipboard owners need not expose all Win32 formats via OLE enumeration.
    if (data->selection_type == DataInterchange::E_CLIPBOARD) {
        if (OpenClipboard(nullptr)) {
            for (UINT id = EnumClipboardFormats(0); id; id = EnumClipboardFormats(id)) {
                const auto mime = ClipboardMarkupMime(id);
                if (!mime.empty() && !DataInterchange_FormatExists(data, mime.c_str()))
                    DataInterchange_FormatAdd(data, mime.c_str());
            }
            CloseClipboard();
        }
        if (!DataInterchange_FormatExists(data, "text/file-uri") && IsClipboardFormatAvailable(CF_HDROP)) {
            DataInterchange_FormatAdd(data, "text/file-uri");
        }
        if (!DataInterchange_FormatExists(data, "text/plain") && (IsClipboardFormatAvailable(CF_UNICODETEXT) || IsClipboardFormatAvailable(CF_TEXT))) {
            DataInterchange_FormatAdd(data, "text/plain");
        }
        UINT cf_html = RegisterClipboardFormat(CFSTR_HTML);
        if (!DataInterchange_FormatExists(data, "text/html") && cf_html && IsClipboardFormatAvailable(cf_html)) {
            DataInterchange_FormatAdd(data, "text/html");
        }
        UINT cf_png = RegisterClipboardFormatA("PNG");
        if (!DataInterchange_FormatExists(data, "image/png") && cf_png && IsClipboardFormatAvailable(cf_png)) {
            DataInterchange_FormatAdd(data, "image/png");
        }
        if (!DataInterchange_FormatExists(data, "image/bmp") && (IsClipboardFormatAvailable(CF_DIB) || IsClipboardFormatAvailable(CF_DIBV5))) {
            DataInterchange_FormatAdd(data, "image/bmp");
        }
    }

    return S_OK;
}

void DataInterchange_Select(P_INSTANCE(DataInterchange) data, utf8_string_struct format)
{
    Application_DiagnosticMessage("Clipboard backend: Windows (OLE) operation=select");

    FORMATETC fmt = { 0, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };

    std::string f = format.c_str;
    if (f == "text/plain") fmt.cfFormat = CF_UNICODETEXT;
    else if (f == "text/html") fmt.cfFormat = RegisterClipboardFormat(CFSTR_HTML);
    else if (f == "text/file-uri") fmt.cfFormat = CF_HDROP;
    else if (f == "image/png") fmt.cfFormat = RegisterClipboardFormatA("PNG");
    else if (f == "image/bmp") {
        fmt.cfFormat = CF_DIB;
        if (data && data->context && ((IDataObject *)data->context)->QueryGetData(&fmt) != S_OK) {
            fmt.cfFormat = CF_DIBV5;
        }
    } else fmt.cfFormat = static_cast<CLIPFORMAT>(ClipboardMarkupFormat(f));

    if (!data || !data->context) {
        handleDataInterchangeError(data ? data->m_handle : nullptr, data, ((std::string) mod_header() + " DataInterchange context is null.").c_str());
        return;
    }

    STGMEDIUM stg = {};
    bool framed = PortableMime(f) && !TextMime(f) && f != "image/png" && f != "image/bmp";
    HRESULT hr = fmt.cfFormat ? ((IDataObject *)data->context)->GetData(&fmt, &stg) : DV_E_FORMATETC;
    if (FAILED(hr) && framed) {
        // External applications may publish the bare registered MIME name.
        // Their HGLOBAL does not communicate a logical byte length.
        fmt.cfFormat = static_cast<CLIPFORMAT>(RegisterClipboardFormatA(f.c_str()));
        hr = fmt.cfFormat ? ((IDataObject *)data->context)->GetData(&fmt, &stg) : DV_E_FORMATETC;
        framed = false;
    }

    if (SUCCEEDED(hr)) {
        if (f == "text/plain") {
            LPWSTR lpszText = static_cast<LPWSTR>(GlobalLock(stg.hGlobal));
            if (lpszText != nullptr) {
                std::wstring ws(lpszText);
                int size_needed = WideCharToMultiByte(CP_UTF8, 0, ws.c_str(), (int)ws.length(), NULL, 0, NULL, NULL);
                std::string text_data(size_needed, 0);
                if (size_needed > 0) {
                    WideCharToMultiByte(CP_UTF8, 0, ws.c_str(), (int)ws.length(), &text_data[0], size_needed, NULL, NULL);
                }
                GlobalUnlock(stg.hGlobal);

                DataInterchange_SelectionSet(data, format, (P_INSTANCE(void))text_data.c_str(), text_data.length());
            }
        } else if (f == "text/html") {
            char* lpszText = static_cast<char*>(GlobalLock(stg.hGlobal));
            if (lpszText != nullptr) {
                size_t max_size = GlobalSize(stg.hGlobal);
                size_t data_size = strnlen(lpszText, max_size);
                const char* fragment = nullptr;
                size_t fragment_size = 0;
                UnwrapCfHtml(lpszText, data_size, fragment, fragment_size);
                DataInterchange_SelectionSet(data, format, (P_INSTANCE(void))fragment, fragment_size);
                GlobalUnlock(stg.hGlobal);
            }
        } else if (PortableMime(f) && f != "image/png" && f != "image/bmp" && f != "text/file-uri") {
            if (char* bytes = static_cast<char*>(GlobalLock(stg.hGlobal))) {
                const size_t capacity = GlobalSize(stg.hGlobal);
                if (TextMime(f)) {
                    DataInterchange_SelectionSet(data, format, bytes, strnlen(bytes, capacity));
                } else if (framed) {
                    uint64_t length = 0;
                    if (capacity >= sizeof(length)) memcpy(&length, bytes, sizeof(length));
                    if (capacity >= sizeof(length) && length <= capacity - sizeof(length))
                        DataInterchange_SelectionSet(data, format, bytes + sizeof(length), static_cast<size_t>(length));
                    else
                        handleDataInterchangeError(data->m_handle, data, "Invalid CrystalCatalyst byte format length.");
                } else {
                    DataInterchange_SelectionSet(data, format, bytes, capacity);
                }
                GlobalUnlock(stg.hGlobal);
            }
        } else if (f == "image/png") {
            void* pBytes = GlobalLock(stg.hGlobal);
            if (pBytes != nullptr) {
                size_t data_size = GlobalSize(stg.hGlobal);
                DataInterchange_SelectionSet(data, format, pBytes, data_size);
                GlobalUnlock(stg.hGlobal);
            }
        } else if (f == "image/bmp") {
            void* pBytes = GlobalLock(stg.hGlobal);
            if (pBytes != nullptr) {
                size_t dib_size = GlobalSize(stg.hGlobal);
                std::vector<uint8_t> bmpData;
                if (DibToBmpStream(pBytes, dib_size, bmpData)) {
                    DataInterchange_SelectionSet(data, format, bmpData.data(), bmpData.size());
                } else {
                    DataInterchange_SelectionSet(data, format, pBytes, dib_size);
                }
                GlobalUnlock(stg.hGlobal);
            }
        } else if (f == "text/file-uri") {
            // DragQueryFile takes the HGLOBAL handle, not a GlobalLock pointer.
            HDROP hDrop = reinterpret_cast<HDROP>(stg.hGlobal);
            uint32_t fileCount = DragQueryFileW(hDrop, 0xFFFFFFFF, nullptr, 0);
            std::string paths;
            bool valid = fileCount > 0;
            for (uint32_t i = 0; valid && i < fileCount; ++i) {
                UINT cch = DragQueryFileW(hDrop, i, nullptr, 0);
                std::vector<WCHAR> path(cch + 1, 0);
                valid = cch && DragQueryFileW(hDrop, i, path.data(), cch + 1) == cch;
                if (!valid) break;
                int bytes = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS,
                    path.data(), (int)cch, nullptr, 0, nullptr, nullptr);
                if (bytes <= 0) { valid = false; break; }
                std::string utf8(bytes, '\0');
                valid = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS,
                    path.data(), (int)cch, utf8.data(), bytes, nullptr, nullptr) == bytes;
                paths += utf8 + "\n";
            }
            if (!valid) {
                ReleaseStgMedium(&stg);
                handleDataInterchangeError(data->m_handle, data, "Invalid CF_HDROP file list.");
                return;
            }
            DataInterchange_SelectionSet(data, "text/file-uri", (void*)paths.data(), paths.size());
        }
        ReleaseStgMedium(&stg);

		if (data->selection_type == DataInterchange::E_DND) {
    	    data->m_handle->crystal_window->callbacks.on_drag_receive_drop(data->m_handle, (P_INSTANCE(DragDropData)) data);
        } else if (data->selection_type == DataInterchange::E_CLIPBOARD &&
                 data->m_handle->crystal_window->callbacks.on_clipboard_receive_data)
            data->m_handle->crystal_window->callbacks.on_clipboard_receive_data(data->m_handle, data);

    } else {
        std::stringstream ss;
        ss << mod_header() << " GetData failed for format " << f << ". HRESULT: " << std::hex << hr;
        handleDataInterchangeError(data ? data->m_handle : nullptr, data, ss.str());
    }
}
}