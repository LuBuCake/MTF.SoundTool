/*
    This file is part of MTF Sound Tool.
    MTF Sound Tool is free software: you can redistribute it
    and/or modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation, either version 3 of
    the License, or (at your option) any later version.
    MTF Sound Tool is distributed in the hope that it will
    be useful, but WITHOUT ANY WARRANTY; without even the implied
    warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
    See the GNU General Public License for more details.
    You should have received a copy of the GNU General Public License
    along with MTF Sound Tool. If not, see <https://www.gnu.org/licenses/>6.
*/

namespace MTF.SoundTool.Base.Helpers
{
    public enum SPACVersion
    {
        LostPlanet = 3,
        RE5 = 4,
        RE6 = 13,
    }

    public enum FWSEVersion
    {
        MTF2 = 2
    }

    public enum STRQVersion
    {
        RE5 = 18,
        RE6 = 28,
        REV1 = 1,
        REV2 = 2,
        RE0 = 4,
        UMVC3 = 99,
        MM11 = 8,
        MERC3D = 32,
        MHGEN = 98
    }

    public enum MCAVersion
    {
        V_A = 0x03, // Resident Evil Mercenaries 3D, Super Street Fighter IV 3D
        V_B = 0x04, // EX Troopers, Ace Attourney 5
        V_C = 0x05, // Ace Attourney 6, Monster Hunter Generations
    }
}
