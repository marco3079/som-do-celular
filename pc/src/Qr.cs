// Gerador mínimo de QR Code: versão 4, correção L, modo byte, máscara 0 (até 78 bytes).
using System;
using System.Text;

namespace SomDoCelular
{
    static class Qr
    {
        const int Size = 33, DataLen = 80, EccLen = 20;

        public static bool[,] Encode(string text)
        {
            byte[] raw = Encoding.UTF8.GetBytes(text);
            if (raw.Length > 78) throw new ArgumentException("Texto longo demais para o QR");

            // Dados: modo (4 bits), tamanho (8 bits), conteúdo, terminador e preenchimento.
            var data = new byte[DataLen + EccLen];
            int bit = 0;
            Put(data, ref bit, 4, 4);
            Put(data, ref bit, raw.Length, 8);
            foreach (byte b in raw) Put(data, ref bit, b, 8);
            bit += Math.Min(4, DataLen * 8 - bit);
            int pos = (bit + 7) / 8;
            for (int k = 0; pos < DataLen; pos++, k++) data[pos] = (byte)(k % 2 == 0 ? 0xEC : 0x11);
            Ecc(data);

            var m = new bool[Size, Size];   // [linha, coluna]
            var used = new bool[Size, Size];
            Finder(m, used, 0, 0); Finder(m, used, 0, Size - 7); Finder(m, used, Size - 7, 0);
            for (int i = 8; i < Size - 8; i++)
            {
                m[6, i] = m[i, 6] = i % 2 == 0;
                used[6, i] = used[i, 6] = true;
            }
            for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                {
                    m[26 + y, 26 + x] = Math.Max(Math.Abs(x), Math.Abs(y)) != 1;
                    used[26 + y, 26 + x] = true;
                }

            // Formato: nível L + máscara 0, já com BCH e XOR.
            const int fmt = 0x77C4;
            for (int i = 0; i < 15; i++)
            {
                bool on = ((fmt >> i) & 1) == 1;
                int r = i < 6 ? i : i < 8 ? i + 1 : Size - 15 + i;
                m[r, 8] = on; used[r, 8] = true;
                int c = i < 8 ? Size - 1 - i : i == 8 ? 7 : 14 - i;
                m[8, c] = on; used[8, c] = true;
            }
            m[Size - 8, 8] = true; used[Size - 8, 8] = true;

            int idx = 0; bool up = true;
            for (int col = Size - 1; col > 0; col -= 2)
            {
                if (col == 6) col--;
                for (int k = 0; k < Size; k++)
                {
                    int row = up ? Size - 1 - k : k;
                    for (int c = col; c > col - 2; c--)
                    {
                        if (used[row, c]) continue;
                        bool on = idx < data.Length * 8 && ((data[idx / 8] >> (7 - idx % 8)) & 1) == 1;
                        idx++;
                        m[row, c] = on ^ ((row + c) % 2 == 0);
                    }
                }
                up = !up;
            }
            return m;
        }

        static void Put(byte[] d, ref int bit, int v, int n)
        {
            for (int i = n - 1; i >= 0; i--, bit++)
                if (((v >> i) & 1) == 1) d[bit / 8] |= (byte)(0x80 >> (bit % 8));
        }

        static void Finder(bool[,] m, bool[,] used, int r, int c)
        {
            for (int y = -1; y <= 7; y++)
                for (int x = -1; x <= 7; x++)
                {
                    int rr = r + y, cc = c + x;
                    if (rr < 0 || cc < 0 || rr >= Size || cc >= Size) continue;
                    int d = Math.Max(Math.Abs(x - 3), Math.Abs(y - 3));
                    m[rr, cc] = d != 2 && d <= 3;
                    used[rr, cc] = true;
                }
        }

        static int Mul(int a, int b)
        {
            int r = 0;
            for (; b > 0; b >>= 1)
            {
                if ((b & 1) == 1) r ^= a;
                a <<= 1;
                if ((a & 0x100) != 0) a ^= 0x11D;
            }
            return r;
        }

        // Reed-Solomon: resto da divisão pelo polinômio gerador de grau 20.
        static void Ecc(byte[] d)
        {
            var g = new int[EccLen];
            g[EccLen - 1] = 1;
            int root = 1;
            for (int i = 0; i < EccLen; i++)
            {
                for (int j = 0; j < EccLen; j++)
                {
                    g[j] = Mul(g[j], root);
                    if (j + 1 < EccLen) g[j] ^= g[j + 1];
                }
                root = Mul(root, 2);
            }
            var rem = new int[EccLen];
            for (int i = 0; i < DataLen; i++)
            {
                int f = d[i] ^ rem[0];
                Array.Copy(rem, 1, rem, 0, EccLen - 1);
                rem[EccLen - 1] = 0;
                for (int j = 0; j < EccLen; j++) rem[j] ^= Mul(g[j], f);
            }
            for (int j = 0; j < EccLen; j++) d[DataLen + j] = (byte)rem[j];
        }
    }
}
