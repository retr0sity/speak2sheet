# Speak2Sheet as a website

**https://retr0sity.github.io/speak2sheet/**

The same grading by voice, in a browser and without an installation. The gradebook and the voice never leave the computer: there is no server that receives them, only files that the browser downloads.

## How it works

| Part | Where it comes from |
|---|---|
| Understanding names, numbers and commands, reading and writing spreadsheets (Excel, OpenDocument, CSV) | The app's own C# code from `Speak2Sheet/Assets/script/Core`, compiled for the browser (.NET WebAssembly) |
| Speech recognition | The app's model, Cohere Transcribe 2.0 Nano, in a [version for browsers](https://huggingface.co/rjwittams/cohere-transcribe-2-nano-onnx-q4), run by ONNX Runtime Web on the graphics card (WebGPU) or the processor |
| The page | Plain HTML, CSS and JavaScript in `wwwroot`; icons, fonts and texts are copied from the app |

It is not a Unity web build: Unity's speech library and file access do not exist in browsers, so what remained of Unity would only have made the page heavier.

The model (about 270 MB, or 293 MB without a suitable graphics card) is downloaded from Hugging Face the first time, after a click, and checked against its fingerprint. The browser then keeps it, and the site also works without the internet.

## Browsers

| | Chrome, Edge (computer) | Firefox, Safari, phones |
|---|---|---|
| Saves into the file itself | Yes | No, Save downloads a copy |
| Speech recognition | Fast with a graphics card | Fast where WebGPU is available, otherwise slower |

Tested in Edge on Windows. The other browsers have not been tried yet.

## What the browser keeps

Besides the speech model and the settings, the browser keeps what is open, so that grading can continue after the computer or the browser closed unexpectedly. Where the site can write into the file itself, this is a reference to the file, with a copy only while some grades are not in it yet; elsewhere it is always a copy. It stays on the computer and is removed when the site is next opened after a proper end.

## Try it on your own computer

Needs [Node.js](https://nodejs.org) 22 or newer and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
cd web
npm ci
npm run build
npm start
```

Then open http://localhost:8080. The finished site is in `web/dist`.

## Where it is online

`dist` is an ordinary folder of files, so any web host will do. It needs HTTPS, because browsers only allow the microphone there.

**GitHub Pages** hosts it for free. Every push to `web-version` that passes the tests updates the site (`.github/workflows/website.yml`). To stop that, delete the repository variable `PUBLISH_WEBSITE`; to take the site down, use *Settings → Pages → Unpublish*.

To set up the same in a copy of this repository:

1. *Settings → Pages → Source*: choose **GitHub Actions**.
2. *Settings → Environments → github-pages → Deployment branches*: add `web-version`.
3. *Settings → Secrets and variables → Actions → Variables*: add `PUBLISH_WEBSITE` with the value `yes`.
4. *Actions → Website*: run the latest one again.

**Elsewhere:** upload the contents of `dist`. A single file is 29 MB, which some free hosts do not accept. A host that lets you set headers can send `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp`; otherwise `service-worker.js` adds them.

## Keep it up to date

The website is a branch of its own. To bring in what changed in the app, merge `develop` into `web-version`.

## Licences

Speech model and the code in `wwwroot/speech` taken from [Earshot](https://github.com/rjwittams/earshot): Apache 2.0. ONNX Runtime Web and .NET: MIT. Inter: SIL Open Font License. The texts are in `dist/licenses` and `dist/speech`.
