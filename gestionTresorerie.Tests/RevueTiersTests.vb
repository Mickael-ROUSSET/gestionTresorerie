Option Strict On
Imports System.Data
Imports gestionTresorerie
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Newtonsoft.Json.Linq

<TestClass>
Public Class RevueTiersTests
    <TestMethod>
    Public Sub RapprocheNomAccentsEtDeuxAdressesDuMemeTiers()
        Dim table As New DataTable()
        For Each champ In {"nom","prenom","raisonSociale","adresse"}
            table.Columns.Add(champ)
        Next
        table.Rows.Add("Noël","Élise",Nothing,"Rue A")
        table.Rows.Add("Noël","Élise",Nothing,"Rue B")
        table.Rows.Add("Noël","Jean",Nothing,"Rue C")
        Dim lu=JObject.Parse("{'nom':' NOEL ','prenom':'Elise'}")
        Assert.AreEqual(2,table.AsEnumerable().Count(Function(r) RevueTiers.Correspond(r,lu)))
    End Sub

    <TestMethod>
    Public Sub FactureEmiseProposeLesCoordonneesDuDestinataire()
        Dim facture As New Facture With {.fournisseur_nom="AGUMAAA"}
        Dim resultat=RevueTiers.Extraire(facture,JObject.Parse("{'donnees_extraites':{'identite':{'destinataire_nom':'Martin','destinataire_mail':'client@example.invalid','fournisseur_mail':'asso@example.invalid'}}}"))
        Assert.AreEqual("Martin",resultat.Value(Of String)("nom"))
        Assert.AreEqual("client@example.invalid",resultat.Value(Of String)("mail"))
    End Sub
    <STATestMethod, TestCategory("LocalDbIntegration")>
    Public Sub OuvreLesTroisVuesDepuisLaFenetreDesParticipants()
        If Environment.GetEnvironmentVariable("AGUMAAA_RUN_LOCALDB_INTEGRATION")<>"1" Then Assert.Inconclusive()
        Dim store As New SqlDocumentTestStore()
        store.Initialize()
        Using cn=SqlDocumentTestStore.OpenTest(), fenetre As New FrmParticipants(cn,True)
            fenetre.Show()
            Dim vue=fenetre.Controls.OfType(Of System.Windows.Forms.TableLayoutPanel)().Single().Controls.OfType(Of System.Windows.Forms.FlowLayoutPanel)().First().Controls.OfType(Of System.Windows.Forms.ComboBox)().First()
            For Each libelle In {"Synthèse des tiers","Par activité","Par année"}
                vue.SelectedItem=libelle
                Assert.AreEqual(libelle,vue.Text)
            Next
            Dim layout=fenetre.Controls.OfType(Of System.Windows.Forms.TableLayoutPanel)().Single()
            Dim liste=layout.Controls.OfType(Of System.Windows.Forms.DataGridView)().Single()
            Assert.AreEqual(System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill,liste.AutoSizeColumnsMode)
            Assert.IsTrue(liste.AllowUserToResizeColumns)
            fenetre.Width=600
            System.Windows.Forms.Application.DoEvents()
            Dim largeur=liste.Columns.GetColumnsWidth(System.Windows.Forms.DataGridViewElementStates.Visible)
            fenetre.Width=780
            System.Windows.Forms.Application.DoEvents()
            Dim largeurApres=liste.Columns.GetColumnsWidth(System.Windows.Forms.DataGridViewElementStates.Visible)
            Assert.IsTrue(largeurApres>largeur,$"Colonnes {largeur} → {largeurApres}, grille {liste.ClientSize.Width}, fenêtre {fenetre.Width}")
            Assert.IsTrue(Math.Abs(liste.ClientSize.Width-liste.RowHeadersWidth-largeurApres)<=System.Windows.Forms.SystemInformation.VerticalScrollBarWidth+4)
            Dim colonne=liste.Columns(1)
            Dim avant=colonne.Width
            colonne.Width=avant+20
            Assert.IsTrue(colonne.Width>avant)

            Dim grille=layout.Controls.OfType(Of System.Windows.Forms.GroupBox)().Single().Controls.OfType(Of System.Windows.Forms.DataGridView)().Single()
            Dim exemple As New DataTable()
            exemple.Columns.Add("cheminDoc")
            Dim image=IO.Path.Combine(IO.Path.GetTempPath(),Guid.NewGuid().ToString("N") & ".png")
            Try
                Using miniature As New System.Drawing.Bitmap(2,2)
                    miniature.Save(image,System.Drawing.Imaging.ImageFormat.Png)
                End Using
                exemple.Rows.Add(image)
                grille.DataSource=exemple
                Dim cellule=grille.Rows(0).Cells("Document")
                Assert.AreEqual(IO.Path.GetFileName(image),CStr(cellule.FormattedValue))
                Assert.AreEqual(image,CStr(cellule.Value))
                Dim apercuOuvert=False
                Using minuterie As New System.Windows.Forms.Timer With {.Interval=100}
                    AddHandler minuterie.Tick, Sub()
                        Dim apercu=System.Windows.Forms.Application.OpenForms.OfType(Of FrmDocumentFilePreview)().FirstOrDefault()
                        If apercu IsNot Nothing Then
                            apercuOuvert=True
                            apercu.Close()
                        End If
                    End Sub
                    minuterie.Start()
                    GetType(System.Windows.Forms.DataGridView).GetMethod("OnCellContentClick",Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Instance).Invoke(grille,{New System.Windows.Forms.DataGridViewCellEventArgs(cellule.ColumnIndex,0)})
                End Using
                Assert.IsTrue(apercuOuvert)
            Finally
                IO.File.Delete(image)
            End Try
            fenetre.Close()
        End Using
    End Sub

    <TestMethod, TestCategory("LocalDbIntegration")>
    Public Sub DeuxCoursEtDeuxJustificatifsComptentUneSeulePersonneParAnnee()
        If Environment.GetEnvironmentVariable("AGUMAAA_RUN_LOCALDB_INTEGRATION")<>"1" Then Assert.Inconclusive()
        Dim store As New SqlDocumentTestStore()
        store.Initialize()
        Using cn=SqlDocumentTestStore.OpenTest(), tx=cn.BeginTransaction(IsolationLevel.Serializable)
            Dim lu=JObject.Parse("{'nom':'Participant fictif'}")
            lu("nom")=Guid.NewGuid().ToString("N")
            Dim revue As New RevueTiers With {.Valeurs=lu,.CandidatsInitiaux=Array.Empty(Of Integer)(),.Activite="Gym fictive",.Annee=2026,.RoleCours="Douce"}
            Dim tiers=revue.Enregistrer(cn,tx,lu)
            Using cmd As New System.Data.SqlClient.SqlCommand("INSERT dbo.Documents(dateDoc,cheminDoc) OUTPUT inserted.idDoc VALUES(GETDATE(),N'fictif')",cn,tx)
                Dim doc1=CInt(cmd.ExecuteScalar())
                Dim doc2=CInt(cmd.ExecuteScalar())
                revue.Rattacher(cn,tx,doc1,tiers)
                revue.Rattacher(cn,tx,doc1,tiers)
                revue.Rattacher(cn,tx,doc2,tiers)
                revue.RoleCours="Tonique"
                revue.Rattacher(cn,tx,0,tiers)
                cmd.Parameters.AddWithValue("@t",tiers)
                For Each attendu In New Dictionary(Of String,Integer) From {{"VueParticipantsActivite",2},{"VueParticipantsAnnee",1},{"JustificatifParticipation",2}}
                    cmd.CommandText="SELECT COUNT(*) FROM dbo." & attendu.Key & " WHERE TiersId=@t"
                    Assert.AreEqual(attendu.Value,CInt(cmd.ExecuteScalar()),attendu.Key)
                Next
            End Using
            tx.Rollback()
        End Using
    End Sub
End Class
