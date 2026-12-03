# TimeKeywordIssue Class

**Namespace:** `Eleris.FitsNet.Wcs`

**Inheritance:** `object` → `TimeKeywordIssue`

A time keyword that a [`TimeFrame`](Eleris.FitsNet.Wcs.TimeFrame.md) could not use and left out.

```csharp
public sealed class TimeKeywordIssue
```

## Properties

| Member | Description |
| --- | --- |
| [`Keyword`](#eleris-fitsnet-wcs-timekeywordissue-keyword) | The keyword. |
| [`Message`](#eleris-fitsnet-wcs-timekeywordissue-message) | Why it could not be used. |

## Methods

| Member | Description |
| --- | --- |
| [`ToString()`](#eleris-fitsnet-wcs-timekeywordissue-tostring) | The message. |

## Property details

<a id="eleris-fitsnet-wcs-timekeywordissue-keyword"></a>
### `Keyword`

The keyword.

```csharp
public string Keyword { get; }
```

<a id="eleris-fitsnet-wcs-timekeywordissue-message"></a>
### `Message`

Why it could not be used.

```csharp
public string Message { get; }
```

## Method details

<a id="eleris-fitsnet-wcs-timekeywordissue-tostring"></a>
### `ToString()`

The message.

```csharp
public override string ToString()
```
