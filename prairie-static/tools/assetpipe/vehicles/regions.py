"""Texture atlas layouts shared by the modelling scripts and the painters. Rectangles are pixels from the top left: x, y, w, h."""
import numpy as np
PRINT = (2048, 2048, dict(radio=(0, 0, 1024, 300), hvac=(0, 300, 1024, 360), switches=(1024, 0, 512, 256), clock=(1536, 0, 512, 160), cb=(1024, 256, 640, 216), prndl=(1664, 256, 384, 96), map=(0, 660, 1024, 740), cup=(1024, 512, 1024, 384), log=(1024, 896, 512, 664), visor=(1536, 896, 512, 256), patch=(1536, 1152, 256, 256), battery=(1792, 1152, 256, 128), placard=(1536, 1408, 256, 340), probe=(1792, 1408, 256, 256), mapback=(0, 1400, 1024, 420), stick1=(1024, 1560, 256, 256), stick2=(1280, 1560, 256, 256), white=(1800, 1700, 64, 64), black=(1900, 1700, 64, 64), handset=(1536, 160, 256, 96), tablet=(1024, 1816, 512, 128)))
SEAT = (2048, 2048, dict(cushion=(0, 0, 1024, 900), back=(1024, 0, 1024, 1100), head=(0, 900, 512, 330), side=(512, 900, 512, 330), bench=(0, 1230, 1024, 818), benchback=(1024, 1100, 1024, 948)))
def rect(atlas, name, pad=0.0):
    """(u0, v0, u1, v1) with v up."""
    W, H, R = atlas; x, y, w, h = R[name]; return (x + pad) / W, 1 - (y + h - pad) / H, (x + w - pad) / W, 1 - (y + pad) / H
def put(m, atlas, name, pad=1.0):
    """Maps a part's 0-1 UVs into an atlas region."""
    a, b, c, d = rect(atlas, name, pad); m.uv = np.array([a, b]) + np.clip(m.uv, 0, 1) * np.array([c - a, d - b]); return m
# instrument cluster: a 0.372 x 0.128 m plate; dial centres (metres from the plate centre), radius, needle sweep start and end (degrees, 0 = up, clockwise positive), full scale
PLATE = (0.372, 0.128)
DIALS = dict(rpm=((-.062, .000), .0520, -125, 125, (0, 6000)), speed=((.062, .000), .0520, -125, 125, (0, 120)), fuel=((-.148, .028), .0245, -60, 60, (0, 1)), oil=((-.148, -.031), .0245, -60, 60, (0, 80)), temp=((.148, .028), .0245, -60, 60, (0, 1)), volts=((.148, -.031), .0245, -60, 60, (8, 18)))
def focus(w, k=.70): """Gives the seat's face more of the map than its underside; w runs once round the section from the bottom centre."""; return w - k * np.sin(2 * np.pi * w) / (2 * np.pi)
DECAL = (1024, 1024, dict(fourx4=(0, 0, 512, 200), door=(0, 200, 1024, 360), bumper=(0, 560, 768, 192), tag=(512, 0, 256, 200), roofnum=(768, 0, 256, 200)))
