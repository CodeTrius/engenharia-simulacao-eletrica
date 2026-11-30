using System.Numerics;

namespace Faisca.Eletrica;

/// <summary>
/// Sistema da análise nodal modificada (MNA), o mesmo método do SPICE: Y·x = b.
/// As incógnitas são as tensões de nó (menos a referência, nó 0) seguidas das correntes de ramo
/// das fontes de tensão ideais. Os valores são fasores eficazes; em CC a parte imaginária é zero.
/// </summary>
public sealed class MnaSystem
{
    private readonly int _nodeUnknowns;
    private readonly Complex[,] _matrix;
    private readonly Complex[] _rhs;

    internal MnaSystem(int nodeCount, int branchCount)
    {
        _nodeUnknowns = nodeCount - 1;
        Size = _nodeUnknowns + branchCount;
        _matrix = new Complex[Size, Size];
        _rhs = new Complex[Size];
    }

    public int Size { get; }

    /// <summary>Admitância <paramref name="admittance"/> ligada entre os nós a e b.</summary>
    public void AddAdmittance(int a, int b, Complex admittance)
    {
        int ia = a - 1, ib = b - 1;
        if (ia >= 0) _matrix[ia, ia] += admittance;
        if (ib >= 0) _matrix[ib, ib] += admittance;
        if (ia >= 0 && ib >= 0)
        {
            _matrix[ia, ib] -= admittance;
            _matrix[ib, ia] -= admittance;
        }
    }

    /// <summary>
    /// Fonte de corrente ideal que empurra <paramref name="current"/> para fora do terminal
    /// <paramref name="plus"/>, pelo circuito externo, de volta ao terminal <paramref name="minus"/>.
    /// </summary>
    public void AddCurrentSource(int plus, int minus, Complex current)
    {
        if (plus > 0) _rhs[plus - 1] += current;
        if (minus > 0) _rhs[minus - 1] -= current;
    }

    /// <summary>
    /// Fonte de tensão ideal no ramo <paramref name="branch"/>: V(plus) − V(minus) = <paramref name="voltage"/>.
    /// A incógnita do ramo é a corrente que entra pelo terminal + e atravessa a fonte até o −
    /// (negativa quando a fonte entrega potência).
    /// </summary>
    public void AddVoltageSource(int branch, int plus, int minus, Complex voltage)
    {
        int j = _nodeUnknowns + branch;
        if (plus > 0)
        {
            _matrix[plus - 1, j] += 1;
            _matrix[j, plus - 1] += 1;
        }
        if (minus > 0)
        {
            _matrix[minus - 1, j] -= 1;
            _matrix[j, minus - 1] -= 1;
        }
        _rhs[j] += voltage;
    }

    /// <summary>Eliminação de Gauss com pivoteamento parcial. As matrizes de cada rede são pequenas.</summary>
    internal Complex[] Solve()
    {
        int n = Size;
        var m = _matrix;
        var x = (Complex[])_rhs.Clone();

        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            double best = m[col, col].Magnitude;
            for (int row = col + 1; row < n; row++)
            {
                double mag = m[row, col].Magnitude;
                if (mag > best)
                {
                    best = mag;
                    pivot = row;
                }
            }
            if (best < 1e-300)
                throw new InvalidOperationException(
                    "Matriz singular: provável laço de fontes de tensão ideais ou fonte ideal em curto.");

            if (pivot != col)
            {
                for (int k = col; k < n; k++)
                    (m[col, k], m[pivot, k]) = (m[pivot, k], m[col, k]);
                (x[col], x[pivot]) = (x[pivot], x[col]);
            }

            for (int row = col + 1; row < n; row++)
            {
                Complex factor = m[row, col] / m[col, col];
                if (factor == Complex.Zero) continue;
                for (int k = col; k < n; k++)
                    m[row, k] -= factor * m[col, k];
                x[row] -= factor * x[col];
            }
        }

        for (int row = n - 1; row >= 0; row--)
        {
            Complex sum = x[row];
            for (int k = row + 1; k < n; k++)
                sum -= m[row, k] * x[k];
            x[row] = sum / m[row, row];
        }
        return x;
    }
}
