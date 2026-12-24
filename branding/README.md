# Huherko Remote graphics

`huherko-remote-icon.svg` is the source of the logo: the letter H as two computers joined by a connection.
`generate.py` draws it and writes every icon and picture of the application, the installer and the documentation.

The logo was made for this project and uses no part of the mRemoteNG logo. It comes under the license of the
project (`COPYING.txt`). The lettering is set in Inter (SIL Open Font License 1.1); only pictures of the text are
distributed, not the font.

| Color | Use |
|-|-|
| `#16232E` | Background, lettering on light |
| `#E8EBEE` | Lettering on dark, installer background |
| `#2DD4BF` | Accent on dark |
| `#0F766E` | Accent on light |

The files `mRemoteNG.ico` and `mRemoteNG_Icon.ico` keep their names: connection files refer to the first one by
name (`Icon="mRemoteNG"`).

## Icons of toolbars, menus and connections

`icons.py` makes them from the glyphs in `icons`:

| Folder | Origin | License |
|-|-|-|
| `icons/fluent` | Fluent UI System Icons by Microsoft, unchanged | MIT, see `icons/fluent/LICENSE` |
| `icons/own` | Drawn for this project | That of the project |

The icons of connections keep their file names, because connection files refer to them (`Icon="Linux"`). Some names are
those of products. The pictures show what the connection is for and use no logo of a company.
