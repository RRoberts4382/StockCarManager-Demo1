"""Render the first Michigan GIS layout review from the public NAIP export."""
import base64
import html
import sys
from pathlib import Path

research = Path(sys.argv[1])
photo = base64.b64encode((research / "NAIP-2022.jpg").read_bytes()).decode("ascii")

# Trace coordinates are pixels in the 1600 by 1152 north-up NAIP export.
# The image is corrected to local ground aspect for the diagram.
race = "M 508,478 C 529,389 570,320 640,252 C 716,180 795,138 876,148 C 963,154 1027,187 1055,248 C 1079,301 1066,357 1044,413 L 927,738 C 895,827 822,878 740,887 C 659,895 573,871 527,814 C 478,754 478,672 482,620 C 485,566 494,519 508,478 Z"
pit = "M 512,726 C 509,685 516,652 536,618 L 609,398 C 624,353 636,306 665,263"
zones = [
    ("Grandstand frontage", 473, 530, 65, 465, "#f8cb71"),
    ("Garage and team hardstand", 665, 464, 594, 370, "#f8cb71"),
    ("Protected recovery staging (candidate)", 751, 551, 595, 690, "#fd8f83"),
    ("Infield camping loops", 793, 789, 597, 825, "#a9e685"),
    ("Exterior camping", 1166, 284, 1086, 257, "#a9e685"),
    ("North infield access", 710, 251, 672, 187, "#ffffff"),
    ("Pit exit area", 665, 263, 676, 290, "#83dcff"),
    ("Pit entry area", 512, 726, 347, 736, "#83dcff"),
    ("Start/finish area", 518, 475, 335, 419, "#ffffff"),
]
zones[0] = (zones[0][0], 473, 530, 330, 512, zones[0][5])

labels = []
for label, x, y, tx, ty, color in zones:
    labels.append(
        f'<path d="M{x},{y} L{tx},{ty}" stroke="{color}" stroke-width="1.5"/>'
        f'<circle cx="{x}" cy="{y}" r="3" fill="{color}"/>'
        f'<text x="{tx + 5}" y="{ty - 4}" fill="{color}">{html.escape(label)}</text>'
    )

svg = f"""<svg xmlns="http://www.w3.org/2000/svg" width="1180" height="1110" viewBox="0 0 1180 1110">
<defs>
  <clipPath id="map"><rect x="20" y="92" width="1140" height="945" rx="8"/></clipPath>
  <marker id="arrow" markerWidth="8" markerHeight="8" refX="6" refY="3" orient="auto">
    <path d="M0,0 L6,3 L0,6 Z" fill="#ffe279"/>
  </marker>
</defs>
<rect width="1180" height="1110" fill="#10151e"/>
<g font-family="Arial, sans-serif">
  <text x="24" y="45" fill="#fff" font-size="30" font-weight="bold">Michigan International Speedway</text>
  <text x="25" y="72" fill="#b9cfe0" font-size="16">GIS Oval V2 | First plan review | Brooklyn, Michigan</text>
  <g clip-path="url(#map)">
    <g transform="translate(-147,61) scale(.90,1.21)">
      <image width="1600" height="1152" href="data:image/jpeg;base64,{photo}" transform="translate(0,-100)"/>
      <g transform="translate(0,-100)">
        <path d="{race}" fill="none" stroke="#10151e" stroke-width="5" opacity=".8"/>
        <path d="{race}" fill="none" stroke="#ffe279" stroke-width="2.2"/>
        <path d="{pit}" fill="none" stroke="#10151e" stroke-width="4.5" opacity=".9"/>
        <path d="{pit}" fill="none" stroke="#83dcff" stroke-width="2" stroke-dasharray="6 3"/>
        <path d="M493,548 L489,575 M981,588 L993,554" fill="none" stroke="#ffe279" stroke-width="2.2" marker-end="url(#arrow)"/>
        <path d="M500,470 L536,482" stroke="#fff" stroke-width="2" stroke-dasharray="2 2"/>
        <g font-size="12" font-weight="bold" style="paint-order:stroke;stroke:#10151e;stroke-width:2.8;stroke-linejoin:round">
          {''.join(labels)}
        </g>
      </g>
    </g>
    <rect x="1002" y="106" width="145" height="67" rx="6" fill="#10151e" opacity=".92"/>
    <path d="M1015,145 h106 m-106,-5 v10 m106,-10 v10 M1127,131 v-14 l-4,5 m4,-5 l4,5" stroke="#fff" fill="none" stroke-width="1.5"/>
    <text x="1015" y="164" fill="white" font-size="12">Approx. 500 ft</text>
    <text x="1111" y="128" fill="white" font-size="12">N</text>
  </g>
  <path d="M25,1060 h25" stroke="#ffe279" stroke-width="3"/>
  <text x="58" y="1065" fill="#fff" font-size="14">Oval alignment trace</text>
  <path d="M225,1060 h25" stroke="#83dcff" stroke-width="3" stroke-dasharray="5 3"/>
  <text x="259" y="1065" fill="#fff" font-size="14">Pit route corridor</text>
  <text x="25" y="1090" fill="#b9cfe0" font-size="13">Michigan NAIP 2022 | Approximate feature positions and pit handoffs | Pavement grades pending</text>
</g>
</svg>"""
(research / "Michigan GIS layout preview.svg").write_text(svg, encoding="utf-8")
