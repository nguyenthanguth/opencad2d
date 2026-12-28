namespace OpenCAD2D.Runtime
{
    /// <summary>What a call answers, or why it was refused, as <see cref="Exception"/> carries it: AutoCAD's names and numbers.</summary>
    public enum ErrorStatus
    {
        /// <summary>AutoCAD's <c>eOK</c>: OK.</summary>
        OK = 0,

        /// <summary>AutoCAD's <c>eNotImplementedYet</c>: not implemented yet.</summary>
        NotImplementedYet = 1,

        /// <summary>AutoCAD's <c>eNotApplicable</c>: not applicable.</summary>
        NotApplicable = 2,

        /// <summary>AutoCAD's <c>eInvalidInput</c>: invalid input.</summary>
        InvalidInput = 3,

        /// <summary>AutoCAD's <c>eAmbiguousInput</c>: ambiguous input.</summary>
        AmbiguousInput = 4,

        /// <summary>AutoCAD's <c>eAmbiguousOutput</c>: ambiguous output.</summary>
        AmbiguousOutput = 5,

        /// <summary>AutoCAD's <c>eOutOfMemory</c>: out of memory.</summary>
        OutOfMemory = 6,

        /// <summary>AutoCAD's <c>eBufferTooSmall</c>: buffer too small.</summary>
        BufferTooSmall = 7,

        /// <summary>AutoCAD's <c>eInvalidOpenState</c>: invalid open state.</summary>
        InvalidOpenState = 8,

        /// <summary>AutoCAD's <c>eEntityInInactiveLayout</c>: entity in inactive layout.</summary>
        EntityInInactiveLayout = 9,

        /// <summary>AutoCAD's <c>eHandleExists</c>: handle exists.</summary>
        HandleExists = 10,

        /// <summary>AutoCAD's <c>eNullHandle</c>: null handle.</summary>
        NullHandle = 11,

        /// <summary>AutoCAD's <c>eBrokenHandle</c>: broken handle.</summary>
        BrokenHandle = 12,

        /// <summary>AutoCAD's <c>eUnknownHandle</c>: unknown handle.</summary>
        UnknownHandle = 13,

        /// <summary>AutoCAD's <c>eHandleInUse</c>: handle in use.</summary>
        HandleInUse = 14,

        /// <summary>AutoCAD's <c>eNullObjectPointer</c>: null object pointer.</summary>
        NullObjectPointer = 15,

        /// <summary>AutoCAD's <c>eNullObjectId</c>: null object id.</summary>
        NullObjectId = 16,

        /// <summary>AutoCAD's <c>eNullBlockName</c>: null block name.</summary>
        NullBlockName = 17,

        /// <summary>AutoCAD's <c>eContainerNotEmpty</c>: container not empty.</summary>
        ContainerNotEmpty = 18,

        /// <summary>AutoCAD's <c>eNullEntityPointer</c>: null entity pointer.</summary>
        NullEntityPointer = 20,

        /// <summary>AutoCAD's <c>eIllegalEntityType</c>: illegal entity type.</summary>
        IllegalEntityType = 21,

        /// <summary>AutoCAD's <c>eKeyNotFound</c>: key not found.</summary>
        KeyNotFound = 22,

        /// <summary>AutoCAD's <c>eDuplicateKey</c>: duplicate key.</summary>
        DuplicateKey = 23,

        /// <summary>AutoCAD's <c>eInvalidIndex</c>: invalid index.</summary>
        InvalidIndex = 24,

        /// <summary>AutoCAD's <c>eDuplicateIndex</c>: duplicate index.</summary>
        DuplicateIndex = 25,

        /// <summary>AutoCAD's <c>eAlreadyInDB</c>: already in DB.</summary>
        AlreadyInDB = 26,

        /// <summary>AutoCAD's <c>eOutOfDisk</c>: out of disk.</summary>
        OutOfDisk = 27,

        /// <summary>AutoCAD's <c>eDeletedEntry</c>: deleted entry.</summary>
        DeletedEntry = 28,

        /// <summary>AutoCAD's <c>eNegativeValueNotAllowed</c>: negative value not allowed.</summary>
        NegativeValueNotAllowed = 29,

        /// <summary>AutoCAD's <c>eInvalidExtents</c>: invalid extents.</summary>
        InvalidExtents = 30,

        /// <summary>AutoCAD's <c>eInvalidAdsName</c>: invalid ads name.</summary>
        InvalidAdsName = 31,

        /// <summary>AutoCAD's <c>eInvalidSymbolTableName</c>: invalid symbol table name.</summary>
        InvalidSymbolTableName = 32,

        /// <summary>AutoCAD's <c>eInvalidKey</c>: invalid key.</summary>
        InvalidKey = 33,

        /// <summary>AutoCAD's <c>eWrongObjectType</c>: wrong object type.</summary>
        WrongObjectType = 34,

        /// <summary>AutoCAD's <c>eWrongDatabase</c>: wrong database.</summary>
        WrongDatabase = 35,

        /// <summary>AutoCAD's <c>eObjectToBeDeleted</c>: object to be deleted.</summary>
        ObjectToBeDeleted = 36,

        /// <summary>AutoCAD's <c>eInvalidDwgVersion</c>: invalid dwg version.</summary>
        InvalidDwgVersion = 37,

        /// <summary>AutoCAD's <c>eAnonymousEntry</c>: anonymous entry.</summary>
        AnonymousEntry = 38,

        /// <summary>AutoCAD's <c>eIllegalReplacement</c>: illegal replacement.</summary>
        IllegalReplacement = 39,

        /// <summary>AutoCAD's <c>eEndOfObject</c>: end of object.</summary>
        EndOfObject = 40,

        /// <summary>AutoCAD's <c>eEndOfFile</c>: end of file.</summary>
        EndOfFile = 41,

        /// <summary>AutoCAD's <c>eIsReading</c>: is reading.</summary>
        IsReading = 42,

        /// <summary>AutoCAD's <c>eIsWriting</c>: is writing.</summary>
        IsWriting = 43,

        /// <summary>AutoCAD's <c>eNotOpenForRead</c>: not open for read.</summary>
        NotOpenForRead = 44,

        /// <summary>AutoCAD's <c>eNotOpenForWrite</c>: not open for write.</summary>
        NotOpenForWrite = 45,

        /// <summary>AutoCAD's <c>eNotThatKindOfClass</c>: not that kind of class.</summary>
        NotThatKindOfClass = 46,

        /// <summary>AutoCAD's <c>eInvalidBlockName</c>: invalid block name.</summary>
        InvalidBlockName = 47,

        /// <summary>AutoCAD's <c>eMissingDxfField</c>: missing dxf field.</summary>
        MissingDxfField = 48,

        /// <summary>AutoCAD's <c>eDuplicateDxfField</c>: duplicate dxf field.</summary>
        DuplicateDxfField = 49,

        /// <summary>AutoCAD's <c>eInvalidDxfCode</c>: invalid dxf code.</summary>
        InvalidDxfCode = 50,

        /// <summary>AutoCAD's <c>eInvalidResultBuffer</c>: invalid result buffer.</summary>
        InvalidResultBuffer = 51,

        /// <summary>AutoCAD's <c>eBadDxfSequence</c>: bad dxf sequence.</summary>
        BadDxfSequence = 52,

        /// <summary>AutoCAD's <c>eFilerError</c>: filer error.</summary>
        FilerError = 53,

        /// <summary>AutoCAD's <c>eVertexAfterFace</c>: vertex after face.</summary>
        VertexAfterFace = 54,

        /// <summary>AutoCAD's <c>eInvalidFaceVertexIndex</c>: invalid face vertex index.</summary>
        InvalidFaceVertexIndex = 55,

        /// <summary>AutoCAD's <c>eInvalidMeshVertexIndex</c>: invalid mesh vertex index.</summary>
        InvalidMeshVertexIndex = 56,

        /// <summary>AutoCAD's <c>eOtherObjectsBusy</c>: other objects busy.</summary>
        OtherObjectsBusy = 57,

        /// <summary>AutoCAD's <c>eMustFirstAddBlockToDB</c>: must first add block to DB.</summary>
        MustFirstAddBlockToDB = 58,

        /// <summary>AutoCAD's <c>eCannotNestBlockDefinitions</c>: cannot nest block definitions.</summary>
        CannotNestBlockDefinitions = 59,

        /// <summary>AutoCAD's <c>eDwgRecoveredOK</c>: dwg recovered OK.</summary>
        DwgRecoveredOK = 60,

        /// <summary>AutoCAD's <c>eDwgNotRecoverable</c>: dwg not recoverable.</summary>
        DwgNotRecoverable = 61,

        /// <summary>AutoCAD's <c>eDxfPartiallyRead</c>: dxf partially read.</summary>
        DxfPartiallyRead = 62,

        /// <summary>AutoCAD's <c>eDxfReadAborted</c>: dxf read aborted.</summary>
        DxfReadAborted = 63,

        /// <summary>AutoCAD's <c>eDxbPartiallyRead</c>: dxb partially read.</summary>
        DxbPartiallyRead = 64,

        /// <summary>AutoCAD's <c>eDwgCrcDoesNotMatch</c>: dwg crc does not match.</summary>
        DwgCrcDoesNotMatch = 65,

        /// <summary>AutoCAD's <c>eDwgSentinelDoesNotMatch</c>: dwg sentinel does not match.</summary>
        DwgSentinelDoesNotMatch = 66,

        /// <summary>AutoCAD's <c>eDwgObjectImproperlyRead</c>: dwg object improperly read.</summary>
        DwgObjectImproperlyRead = 67,

        /// <summary>AutoCAD's <c>eNoInputFiler</c>: no input filer.</summary>
        NoInputFiler = 68,

        /// <summary>AutoCAD's <c>eDwgNeedsAFullSave</c>: dwg needs a full save.</summary>
        DwgNeedsAFullSave = 69,

        /// <summary>AutoCAD's <c>eDxbReadAborted</c>: dxb read aborted.</summary>
        DxbReadAborted = 70,

        /// <summary>AutoCAD's <c>eFileLockedByAutoCAD</c>: file locked by auto CAD.</summary>
        FileLockedByAutoCAD = 71,

        /// <summary>AutoCAD's <c>eFileAccessErr</c>: file access err.</summary>
        FileAccessErr = 72,

        /// <summary>AutoCAD's <c>eFileSystemErr</c>: file system err.</summary>
        FileSystemErr = 73,

        /// <summary>AutoCAD's <c>eFileInternalErr</c>: file internal err.</summary>
        FileInternalErr = 74,

        /// <summary>AutoCAD's <c>eFileTooManyOpen</c>: file too many open.</summary>
        FileTooManyOpen = 75,

        /// <summary>AutoCAD's <c>eFileNotFound</c>: file not found.</summary>
        FileNotFound = 76,

        /// <summary>AutoCAD's <c>eDwkLockFileFound</c>: dwk lock file found.</summary>
        DwkLockFileFound = 77,

        /// <summary>AutoCAD's <c>eWasErased</c>: was erased.</summary>
        WasErased = 80,

        /// <summary>AutoCAD's <c>ePermanentlyErased</c>: permanently erased.</summary>
        PermanentlyErased = 81,

        /// <summary>AutoCAD's <c>eWasOpenForRead</c>: was open for read.</summary>
        WasOpenForRead = 82,

        /// <summary>AutoCAD's <c>eWasOpenForWrite</c>: was open for write.</summary>
        WasOpenForWrite = 83,

        /// <summary>AutoCAD's <c>eWasOpenForUndo</c>: was open for undo.</summary>
        WasOpenForUndo = 84,

        /// <summary>AutoCAD's <c>eWasNotifying</c>: was notifying.</summary>
        WasNotifying = 85,

        /// <summary>AutoCAD's <c>eWasOpenForNotify</c>: was open for notify.</summary>
        WasOpenForNotify = 86,

        /// <summary>AutoCAD's <c>eOnLockedLayer</c>: on locked layer.</summary>
        OnLockedLayer = 87,

        /// <summary>AutoCAD's <c>eMustOpenThruOwner</c>: must open thru owner.</summary>
        MustOpenThruOwner = 88,

        /// <summary>AutoCAD's <c>eSubentitiesStillOpen</c>: subentities still open.</summary>
        SubentitiesStillOpen = 89,

        /// <summary>AutoCAD's <c>eAtMaxReaders</c>: at max readers.</summary>
        AtMaxReaders = 90,

        /// <summary>AutoCAD's <c>eIsWriteProtected</c>: is write protected.</summary>
        IsWriteProtected = 91,

        /// <summary>AutoCAD's <c>eIsXRefObject</c>: is x ref object.</summary>
        IsXRefObject = 92,

        /// <summary>AutoCAD's <c>eNotAnEntity</c>: not an entity.</summary>
        NotAnEntity = 93,

        /// <summary>AutoCAD's <c>eHadMultipleReaders</c>: had multiple readers.</summary>
        HadMultipleReaders = 94,

        /// <summary>AutoCAD's <c>eDuplicateRecordName</c>: duplicate record name.</summary>
        DuplicateRecordName = 95,

        /// <summary>AutoCAD's <c>eXRefDependent</c>: x ref dependent.</summary>
        XRefDependent = 96,

        /// <summary>AutoCAD's <c>eSelfReference</c>: self reference.</summary>
        SelfReference = 97,

        /// <summary>AutoCAD's <c>eMissingSymbolTable</c>: missing symbol table.</summary>
        MissingSymbolTable = 98,

        /// <summary>AutoCAD's <c>eMissingSymbolTableRecord</c>: missing symbol table record.</summary>
        MissingSymbolTableRecord = 99,

        /// <summary>AutoCAD's <c>eWasNotOpenForWrite</c>: was not open for write.</summary>
        WasNotOpenForWrite = 100,

        /// <summary>AutoCAD's <c>eCloseWasNotifying</c>: close was notifying.</summary>
        CloseWasNotifying = 101,

        /// <summary>AutoCAD's <c>eCloseModifyAborted</c>: close modify aborted.</summary>
        CloseModifyAborted = 102,

        /// <summary>AutoCAD's <c>eClosePartialFailure</c>: close partial failure.</summary>
        ClosePartialFailure = 103,

        /// <summary>AutoCAD's <c>eCloseFailObjectDamaged</c>: close fail object damaged.</summary>
        CloseFailObjectDamaged = 104,

        /// <summary>AutoCAD's <c>eCannotBeErasedByCaller</c>: cannot be erased by caller.</summary>
        CannotBeErasedByCaller = 105,

        /// <summary>AutoCAD's <c>eCannotBeResurrected</c>: cannot be resurrected.</summary>
        CannotBeResurrected = 106,

        /// <summary>AutoCAD's <c>eWasNotErased</c>: was not erased.</summary>
        WasNotErased = 107,

        /// <summary>AutoCAD's <c>eInsertAfter</c>: insert after.</summary>
        InsertAfter = 110,

        /// <summary>AutoCAD's <c>eFixedAllErrors</c>: fixed all errors.</summary>
        FixedAllErrors = 120,

        /// <summary>AutoCAD's <c>eLeftErrorsUnfixed</c>: left errors unfixed.</summary>
        LeftErrorsUnfixed = 122,

        /// <summary>AutoCAD's <c>eUnrecoverableErrors</c>: unrecoverable errors.</summary>
        UnrecoverableErrors = 123,

        /// <summary>AutoCAD's <c>eNoDatabase</c>: no database.</summary>
        NoDatabase = 124,

        /// <summary>AutoCAD's <c>eExternalDataSizeExceeded</c>: external data size exceeded.</summary>
        ExternalDataSizeExceeded = 125,

        /// <summary>AutoCAD's <c>eRegisteredApplicationIdNotFound</c>: registered application id not found.</summary>
        RegisteredApplicationIdNotFound = 126,

        /// <summary>AutoCAD's <c>eRepeatEntity</c>: repeat entity.</summary>
        RepeatEntity = 127,

        /// <summary>AutoCAD's <c>eRecordNotInTable</c>: record not in table.</summary>
        RecordNotInTable = 128,

        /// <summary>AutoCAD's <c>eIteratorDone</c>: iterator done.</summary>
        IteratorDone = 129,

        /// <summary>AutoCAD's <c>eNullIterator</c>: null iterator.</summary>
        NullIterator = 130,

        /// <summary>AutoCAD's <c>eNotInBlock</c>: not in block.</summary>
        NotInBlock = 131,

        /// <summary>AutoCAD's <c>eOwnerNotInDatabase</c>: owner not in database.</summary>
        OwnerNotInDatabase = 132,

        /// <summary>AutoCAD's <c>eOwnerNotOpenForRead</c>: owner not open for read.</summary>
        OwnerNotOpenForRead = 133,

        /// <summary>AutoCAD's <c>eOwnerNotOpenForWrite</c>: owner not open for write.</summary>
        OwnerNotOpenForWrite = 134,

        /// <summary>AutoCAD's <c>eExplodeBeforeTransform</c>: explode before transform.</summary>
        ExplodeBeforeTransform = 135,

        /// <summary>AutoCAD's <c>eCannotScaleNonUniformly</c>: cannot scale non uniformly.</summary>
        CannotScaleNonUniformly = 136,

        /// <summary>AutoCAD's <c>eNotInDatabase</c>: not in database.</summary>
        NotInDatabase = 137,

        /// <summary>AutoCAD's <c>eNotCurrentDatabase</c>: not current database.</summary>
        NotCurrentDatabase = 138,

        /// <summary>AutoCAD's <c>eIsAnEntity</c>: is an entity.</summary>
        IsAnEntity = 139,

        /// <summary>AutoCAD's <c>eCannotChangeActiveViewport</c>: cannot change active viewport.</summary>
        CannotChangeActiveViewport = 140,

        /// <summary>AutoCAD's <c>eNotInPaperspace</c>: not in paperspace.</summary>
        NotInPaperspace = 141,

        /// <summary>AutoCAD's <c>eCommandWasInProgress</c>: command was in progress.</summary>
        CommandWasInProgress = 142,

        /// <summary>AutoCAD's <c>eGeneralModelingFailure</c>: general modeling failure.</summary>
        GeneralModelingFailure = 150,

        /// <summary>AutoCAD's <c>eOutOfRange</c>: out of range.</summary>
        OutOfRange = 151,

        /// <summary>AutoCAD's <c>eNonCoplanarGeometry</c>: non coplanar geometry.</summary>
        NonCoplanarGeometry = 152,

        /// <summary>AutoCAD's <c>eDegenerateGeometry</c>: degenerate geometry.</summary>
        DegenerateGeometry = 153,

        /// <summary>AutoCAD's <c>eInvalidAxis</c>: invalid axis.</summary>
        InvalidAxis = 154,

        /// <summary>AutoCAD's <c>ePointNotOnEntity</c>: point not on entity.</summary>
        PointNotOnEntity = 155,

        /// <summary>AutoCAD's <c>eSingularPoint</c>: singular point.</summary>
        SingularPoint = 156,

        /// <summary>AutoCAD's <c>eInvalidOffset</c>: invalid offset.</summary>
        InvalidOffset = 157,

        /// <summary>AutoCAD's <c>eNonPlanarEntity</c>: non planar entity.</summary>
        NonPlanarEntity = 158,

        /// <summary>AutoCAD's <c>eCannotExplodeEntity</c>: cannot explode entity.</summary>
        CannotExplodeEntity = 159,

        /// <summary>AutoCAD's <c>eStringTooLong</c>: string too long.</summary>
        StringTooLong = 160,

        /// <summary>AutoCAD's <c>eInvalidSymTableFlag</c>: invalid sym table flag.</summary>
        InvalidSymTableFlag = 161,

        /// <summary>AutoCAD's <c>eUndefinedLineType</c>: undefined line type.</summary>
        UndefinedLineType = 162,

        /// <summary>AutoCAD's <c>eInvalidTextStyle</c>: invalid text style.</summary>
        InvalidTextStyle = 163,

        /// <summary>AutoCAD's <c>eTooFewLineTypeElements</c>: too few line type elements.</summary>
        TooFewLineTypeElements = 164,

        /// <summary>AutoCAD's <c>eTooManyLineTypeElements</c>: too many line type elements.</summary>
        TooManyLineTypeElements = 165,

        /// <summary>AutoCAD's <c>eExcessiveItemCount</c>: excessive item count.</summary>
        ExcessiveItemCount = 166,

        /// <summary>AutoCAD's <c>eIgnoredLinetypeRedefinition</c>: ignored linetype redefinition.</summary>
        IgnoredLinetypeRedefinition = 167,

        /// <summary>AutoCAD's <c>eBadUcs</c>: bad ucs.</summary>
        BadUcs = 168,

        /// <summary>AutoCAD's <c>eBadPaperspaceView</c>: bad paperspace view.</summary>
        BadPaperspaceView = 169,

        /// <summary>AutoCAD's <c>eSomeInputDataLeftUnread</c>: some input data left unread.</summary>
        SomeInputDataLeftUnread = 170,

        /// <summary>AutoCAD's <c>eNoInternalSpace</c>: no internal space.</summary>
        NoInternalSpace = 171,

        /// <summary>AutoCAD's <c>eInvalidDimStyle</c>: invalid dim style.</summary>
        InvalidDimStyle = 172,

        /// <summary>AutoCAD's <c>eInvalidLayer</c>: invalid layer.</summary>
        InvalidLayer = 173,

        /// <summary>AutoCAD's <c>eUserBreak</c>: user break.</summary>
        UserBreak = 180,

        /// <summary>AutoCAD's <c>eDwgNeedsRecovery</c>: dwg needs recovery.</summary>
        DwgNeedsRecovery = 190,

        /// <summary>AutoCAD's <c>eDeleteEntity</c>: delete entity.</summary>
        DeleteEntity = 191,

        /// <summary>AutoCAD's <c>eInvalidFix</c>: invalid fix.</summary>
        InvalidFix = 192,

        /// <summary>AutoCAD's <c>eFiniteStateMachineError</c>: finite state machine error.</summary>
        FiniteStateMachineError = 193,

        /// <summary>AutoCAD's <c>eBadLayerName</c>: bad layer name.</summary>
        BadLayerName = 200,

        /// <summary>AutoCAD's <c>eLayerGroupCodeMissing</c>: layer group code missing.</summary>
        LayerGroupCodeMissing = 201,

        /// <summary>AutoCAD's <c>eBadColorIndex</c>: bad color index.</summary>
        BadColorIndex = 202,

        /// <summary>AutoCAD's <c>eBadLinetypeName</c>: bad linetype name.</summary>
        BadLinetypeName = 203,

        /// <summary>AutoCAD's <c>eBadLinetypeScale</c>: bad linetype scale.</summary>
        BadLinetypeScale = 204,

        /// <summary>AutoCAD's <c>eBadVisibilityValue</c>: bad visibility value.</summary>
        BadVisibilityValue = 205,

        /// <summary>AutoCAD's <c>eProperClassSeparatorExpected</c>: proper class separator expected.</summary>
        ProperClassSeparatorExpected = 206,

        /// <summary>AutoCAD's <c>eBadLineWeightValue</c>: bad line weight value.</summary>
        BadLineWeightValue = 207,

        /// <summary>AutoCAD's <c>eBadColor</c>: bad color.</summary>
        BadColor = 208,

        /// <summary>AutoCAD's <c>ePagerError</c>: pager error.</summary>
        PagerError = 210,

        /// <summary>AutoCAD's <c>eOutOfPagerMemory</c>: out of pager memory.</summary>
        OutOfPagerMemory = 211,

        /// <summary>AutoCAD's <c>ePagerWriteError</c>: pager write error.</summary>
        PagerWriteError = 212,

        /// <summary>AutoCAD's <c>eWasNotForwarding</c>: was not forwarding.</summary>
        WasNotForwarding = 213,

        /// <summary>AutoCAD's <c>eInvalidIdMap</c>: invalid id map.</summary>
        InvalidIdMap = 220,

        /// <summary>AutoCAD's <c>eInvalidOwnerObject</c>: invalid owner object.</summary>
        InvalidOwnerObject = 221,

        /// <summary>AutoCAD's <c>eOwnerNotSet</c>: owner not set.</summary>
        OwnerNotSet = 222,

        /// <summary>AutoCAD's <c>eWrongSubentityType</c>: wrong subentity type.</summary>
        WrongSubentityType = 230,

        /// <summary>AutoCAD's <c>eTooManyVertices</c>: too many vertices.</summary>
        TooManyVertices = 231,

        /// <summary>AutoCAD's <c>eTooFewVertices</c>: too few vertices.</summary>
        TooFewVertices = 232,

        /// <summary>AutoCAD's <c>eNoActiveTransactions</c>: no active transactions.</summary>
        NoActiveTransactions = 250,

        /// <summary>AutoCAD's <c>eNotTopTransaction</c>: not top transaction.</summary>
        NotTopTransaction = 251,

        /// <summary>AutoCAD's <c>eTransactionOpenWhileCommandEnded</c>: transaction open while command ended.</summary>
        TransactionOpenWhileCommandEnded = 252,

        /// <summary>AutoCAD's <c>eInProcessOfCommitting</c>: in process of committing.</summary>
        InProcessOfCommitting = 253,

        /// <summary>AutoCAD's <c>eNotNewlyCreated</c>: not newly created.</summary>
        NotNewlyCreated = 254,

        /// <summary>AutoCAD's <c>eLongTransReferenceError</c>: long trans reference error.</summary>
        LongTransReferenceError = 255,

        /// <summary>AutoCAD's <c>eNoWorkSet</c>: no work set.</summary>
        NoWorkSet = 256,

        /// <summary>AutoCAD's <c>eAlreadyInGroup</c>: already in group.</summary>
        AlreadyInGroup = 260,

        /// <summary>AutoCAD's <c>eNotInGroup</c>: not in group.</summary>
        NotInGroup = 261,

        /// <summary>AutoCAD's <c>eInvalidInterfaceId</c>: invalid interface id.</summary>
        InvalidInterfaceId = 290,

        /// <summary>AutoCAD's <c>eInvalidNormal</c>: invalid normal.</summary>
        InvalidNormal = 291,

        /// <summary>AutoCAD's <c>eInvalidStyle</c>: invalid style.</summary>
        InvalidStyle = 292,

        /// <summary>AutoCAD's <c>eCannotRestoreFromAcisFile</c>: cannot restore from acis file.</summary>
        CannotRestoreFromAcisFile = 300,

        /// <summary>AutoCAD's <c>eMakeMeProxy</c>: make me proxy.</summary>
        MakeMeProxy = 301,

        /// <summary>AutoCAD's <c>eNlsFileNotAvailable</c>: nls file not available.</summary>
        NlsFileNotAvailable = 302,

        /// <summary>AutoCAD's <c>eNotAllowedForThisProxy</c>: not allowed for this proxy.</summary>
        NotAllowedForThisProxy = 303,

        /// <summary>AutoCAD's <c>eNotSupportedInDwgApi</c>: not supported in dwg api.</summary>
        NotSupportedInDwgApi = 310,

        /// <summary>AutoCAD's <c>ePolyWidthLost</c>: poly width lost.</summary>
        PolyWidthLost = 311,

        /// <summary>AutoCAD's <c>eNullExtents</c>: null extents.</summary>
        NullExtents = 312,

        /// <summary>AutoCAD's <c>eBadDwgHeader</c>: bad dwg header.</summary>
        BadDwgHeader = 314,

        /// <summary>AutoCAD's <c>eLockViolation</c>: lock violation.</summary>
        LockViolation = 320,

        /// <summary>AutoCAD's <c>eLockConflict</c>: lock conflict.</summary>
        LockConflict = 321,

        /// <summary>AutoCAD's <c>eDatabaseObjectsOpen</c>: database objects open.</summary>
        DatabaseObjectsOpen = 322,

        /// <summary>AutoCAD's <c>eLockChangeInProgress</c>: lock change in progress.</summary>
        LockChangeInProgress = 323,

        /// <summary>AutoCAD's <c>eVetoed</c>: vetoed.</summary>
        Vetoed = 325,

        /// <summary>AutoCAD's <c>eNoDocument</c>: no document.</summary>
        NoDocument = 330,

        /// <summary>AutoCAD's <c>eNotFromThisDocument</c>: not from this document.</summary>
        NotFromThisDocument = 331,

        /// <summary>AutoCAD's <c>eLispActive</c>: lisp active.</summary>
        LispActive = 332,

        /// <summary>AutoCAD's <c>eTargetDocNotQuiescent</c>: target doc not quiescent.</summary>
        TargetDocNotQuiescent = 333,

        /// <summary>AutoCAD's <c>eDocumentSwitchDisabled</c>: document switch disabled.</summary>
        DocumentSwitchDisabled = 334,

        /// <summary>AutoCAD's <c>eInvalidContext</c>: invalid context.</summary>
        InvalidContext = 335,

        /// <summary>AutoCAD's <c>eCreateFailed</c>: create failed.</summary>
        CreateFailed = 337,

        /// <summary>AutoCAD's <c>eCreateInvalidName</c>: create invalid name.</summary>
        CreateInvalidName = 338,

        /// <summary>AutoCAD's <c>eSetFailed</c>: set failed.</summary>
        SetFailed = 340,

        /// <summary>AutoCAD's <c>eDelDoesNotExist</c>: del does not exist.</summary>
        DelDoesNotExist = 342,

        /// <summary>AutoCAD's <c>eDelIsModelSpace</c>: del is model space.</summary>
        DelIsModelSpace = 343,

        /// <summary>AutoCAD's <c>eDelLastLayout</c>: del last layout.</summary>
        DelLastLayout = 344,

        /// <summary>AutoCAD's <c>eDelUnableToSetCurrent</c>: del unable to set current.</summary>
        DelUnableToSetCurrent = 345,

        /// <summary>AutoCAD's <c>eDelUnableToFind</c>: del unable to find.</summary>
        DelUnableToFind = 346,

        /// <summary>AutoCAD's <c>eRenameDoesNotExist</c>: rename does not exist.</summary>
        RenameDoesNotExist = 348,

        /// <summary>AutoCAD's <c>eRenameIsModelSpace</c>: rename is model space.</summary>
        RenameIsModelSpace = 349,

        /// <summary>AutoCAD's <c>eRenameInvalidLayoutName</c>: rename invalid layout name.</summary>
        RenameInvalidLayoutName = 350,

        /// <summary>AutoCAD's <c>eRenameLayoutAlreadyExists</c>: rename layout already exists.</summary>
        RenameLayoutAlreadyExists = 351,

        /// <summary>AutoCAD's <c>eRenameInvalidName</c>: rename invalid name.</summary>
        RenameInvalidName = 352,

        /// <summary>AutoCAD's <c>eCopyDoesNotExist</c>: copy does not exist.</summary>
        CopyDoesNotExist = 354,

        /// <summary>AutoCAD's <c>eCopyIsModelSpace</c>: copy is model space.</summary>
        CopyIsModelSpace = 355,

        /// <summary>AutoCAD's <c>eCopyFailed</c>: copy failed.</summary>
        CopyFailed = 356,

        /// <summary>AutoCAD's <c>eCopyInvalidName</c>: copy invalid name.</summary>
        CopyInvalidName = 357,

        /// <summary>AutoCAD's <c>eCopyNameExists</c>: copy name exists.</summary>
        CopyNameExists = 358,

        /// <summary>AutoCAD's <c>eProfileDoesNotExist</c>: profile does not exist.</summary>
        ProfileDoesNotExist = 359,

        /// <summary>AutoCAD's <c>eInvalidFileExtension</c>: invalid file extension.</summary>
        InvalidFileExtension = 360,

        /// <summary>AutoCAD's <c>eInvalidProfileName</c>: invalid profile name.</summary>
        InvalidProfileName = 361,

        /// <summary>AutoCAD's <c>eFileExists</c>: file exists.</summary>
        FileExists = 362,

        /// <summary>AutoCAD's <c>eProfileIsInUse</c>: profile is in use.</summary>
        ProfileIsInUse = 363,

        /// <summary>AutoCAD's <c>eCantOpenFile</c>: cant open file.</summary>
        CantOpenFile = 364,

        /// <summary>AutoCAD's <c>eNoFileName</c>: no file name.</summary>
        NoFileName = 365,

        /// <summary>AutoCAD's <c>eRegistryAccessError</c>: registry access error.</summary>
        RegistryAccessError = 366,

        /// <summary>AutoCAD's <c>eRegistryCreateError</c>: registry create error.</summary>
        RegistryCreateError = 367,

        /// <summary>AutoCAD's <c>eBadDxfFile</c>: bad dxf file.</summary>
        BadDxfFile = 368,

        /// <summary>AutoCAD's <c>eUnknownDxfFileFormat</c>: unknown dxf file format.</summary>
        UnknownDxfFileFormat = 369,

        /// <summary>AutoCAD's <c>eMissingDxfSection</c>: missing dxf section.</summary>
        MissingDxfSection = 370,

        /// <summary>AutoCAD's <c>eInvalidDxfSectionName</c>: invalid dxf section name.</summary>
        InvalidDxfSectionName = 371,

        /// <summary>AutoCAD's <c>eNotDxfHeaderGroupCode</c>: not dxf header group code.</summary>
        NotDxfHeaderGroupCode = 372,

        /// <summary>AutoCAD's <c>eUndefinedDxfGroupCode</c>: undefined dxf group code.</summary>
        UndefinedDxfGroupCode = 373,

        /// <summary>AutoCAD's <c>eNotInitializedYet</c>: not initialized yet.</summary>
        NotInitializedYet = 374,

        /// <summary>AutoCAD's <c>eInvalidDxf2dPoint</c>: invalid dxf2d point.</summary>
        InvalidDxf2dPoint = 375,

        /// <summary>AutoCAD's <c>eInvalidDxf3dPoint</c>: invalid dxf3d point.</summary>
        InvalidDxf3dPoint = 376,

        /// <summary>AutoCAD's <c>eBadlyNestedAppData</c>: badly nested app data.</summary>
        BadlyNestedAppData = 378,

        /// <summary>AutoCAD's <c>eIncompleteBlockDefinition</c>: incomplete block definition.</summary>
        IncompleteBlockDefinition = 379,

        /// <summary>AutoCAD's <c>eIncompleteComplexObject</c>: incomplete complex object.</summary>
        IncompleteComplexObject = 380,

        /// <summary>AutoCAD's <c>eBlockDefInEntitySection</c>: block def in entity section.</summary>
        BlockDefInEntitySection = 381,

        /// <summary>AutoCAD's <c>eNoBlockBegin</c>: no block begin.</summary>
        NoBlockBegin = 382,

        /// <summary>AutoCAD's <c>eDuplicateLayerName</c>: duplicate layer name.</summary>
        DuplicateLayerName = 383,

        /// <summary>AutoCAD's <c>eBadPlotStyleName</c>: bad plot style name.</summary>
        BadPlotStyleName = 384,

        /// <summary>AutoCAD's <c>eDuplicateBlockName</c>: duplicate block name.</summary>
        DuplicateBlockName = 385,

        /// <summary>AutoCAD's <c>eBadPlotStyleType</c>: bad plot style type.</summary>
        BadPlotStyleType = 386,

        /// <summary>AutoCAD's <c>eBadPlotStyleNameHandle</c>: bad plot style name handle.</summary>
        BadPlotStyleNameHandle = 387,

        /// <summary>AutoCAD's <c>eUndefineShapeName</c>: undefine shape name.</summary>
        UndefineShapeName = 388,

        /// <summary>AutoCAD's <c>eDuplicateBlockDefinition</c>: duplicate block definition.</summary>
        DuplicateBlockDefinition = 389,

        /// <summary>AutoCAD's <c>eMissingBlockName</c>: missing block name.</summary>
        MissingBlockName = 390,

        /// <summary>AutoCAD's <c>eBinaryDataSizeExceeded</c>: binary data size exceeded.</summary>
        BinaryDataSizeExceeded = 391,

        /// <summary>AutoCAD's <c>eObjectIsReferenced</c>: object is referenced.</summary>
        ObjectIsReferenced = 392,

        /// <summary>AutoCAD's <c>eNoThumbnailBitmap</c>: no thumbnail bitmap.</summary>
        NoThumbnailBitmap = 393,

        /// <summary>AutoCAD's <c>eGuidNoAddress</c>: guid no address.</summary>
        GuidNoAddress = 394,

        /// <summary>AutoCAD's <c>eMustBe0to2</c>: must be0to2.</summary>
        MustBe0to2 = 395,

        /// <summary>AutoCAD's <c>eMustBe0to3</c>: must be0to3.</summary>
        MustBe0to3 = 396,

        /// <summary>AutoCAD's <c>eMustBe0to4</c>: must be0to4.</summary>
        MustBe0to4 = 397,

        /// <summary>AutoCAD's <c>eMustBe0to5</c>: must be0to5.</summary>
        MustBe0to5 = 398,

        /// <summary>AutoCAD's <c>eMustBe0to8</c>: must be0to8.</summary>
        MustBe0to8 = 399,

        /// <summary>AutoCAD's <c>eMustBe1to8</c>: must be1to8.</summary>
        MustBe1to8 = 400,

        /// <summary>AutoCAD's <c>eMustBe1to15</c>: must be1to15.</summary>
        MustBe1to15 = 401,

        /// <summary>AutoCAD's <c>eMustBePositive</c>: must be positive.</summary>
        MustBePositive = 402,

        /// <summary>AutoCAD's <c>eMustBeNonNegative</c>: must be non negative.</summary>
        MustBeNonNegative = 403,

        /// <summary>AutoCAD's <c>eMustBeNonZero</c>: must be non zero.</summary>
        MustBeNonZero = 404,

        /// <summary>AutoCAD's <c>eMustBe1to6</c>: must be1to6.</summary>
        MustBe1to6 = 405,

        /// <summary>AutoCAD's <c>eNoPlotStyleTranslationTable</c>: no plot style translation table.</summary>
        NoPlotStyleTranslationTable = 406,

        /// <summary>AutoCAD's <c>ePlotStyleInColorDependentMode</c>: plot style in color dependent mode.</summary>
        PlotStyleInColorDependentMode = 407,

        /// <summary>AutoCAD's <c>eMaxLayouts</c>: max layouts.</summary>
        MaxLayouts = 408,

        /// <summary>AutoCAD's <c>eNoClassId</c>: no class id.</summary>
        NoClassId = 409,

        /// <summary>AutoCAD's <c>eUndoOperationNotAvailable</c>: undo operation not available.</summary>
        UndoOperationNotAvailable = 410,

        /// <summary>AutoCAD's <c>eUndoNoGroupBegin</c>: undo no group begin.</summary>
        UndoNoGroupBegin = 411,

        /// <summary>AutoCAD's <c>eHatchTooDense</c>: hatch too dense.</summary>
        HatchTooDense = 420,

        /// <summary>AutoCAD's <c>eOpenFileCancelled</c>: open file cancelled.</summary>
        OpenFileCancelled = 430,

        /// <summary>AutoCAD's <c>eNotHandled</c>: not handled.</summary>
        NotHandled = 431,

        /// <summary>AutoCAD's <c>eMakeMeProxyAndResurrect</c>: make me proxy and resurrect.</summary>
        MakeMeProxyAndResurrect = 432,

        /// <summary>AutoCAD's <c>eFileSharingViolation</c>: file sharing violation.</summary>
        FileSharingViolation = 433,

        /// <summary>AutoCAD's <c>eUnsupportedFileFormat</c>: unsupported file format.</summary>
        UnsupportedFileFormat = 434,

        /// <summary>AutoCAD's <c>eObsoleteFileFormat</c>: obsolete file format.</summary>
        ObsoleteFileFormat = 435,

        /// <summary>AutoCAD's <c>eFileMissingSections</c>: file missing sections.</summary>
        FileMissingSections = 436,

        /// <summary>AutoCAD's <c>eRepeatedDwgRead</c>: repeated dwg read.</summary>
        RepeatedDwgRead = 437,

        /// <summary>AutoCAD's <c>eWrongCellType</c>: wrong cell type.</summary>
        WrongCellType = 440,

        /// <summary>AutoCAD's <c>eCannotChangeColumnType</c>: cannot change column type.</summary>
        CannotChangeColumnType = 441,

        /// <summary>AutoCAD's <c>eRowsMustMatchColumns</c>: rows must match columns.</summary>
        RowsMustMatchColumns = 442,

        /// <summary>AutoCAD's <c>eDwgShareDemandLoad</c>: dwg share demand load.</summary>
        DwgShareDemandLoad = 500,

        /// <summary>AutoCAD's <c>eDwgShareReadAccess</c>: dwg share read access.</summary>
        DwgShareReadAccess = 501,

        /// <summary>AutoCAD's <c>eDwgShareWriteAccess</c>: dwg share write access.</summary>
        DwgShareWriteAccess = 502,

        /// <summary>AutoCAD's <c>eLoadFailed</c>: load failed.</summary>
        LoadFailed = 503,

        /// <summary>AutoCAD's <c>eDeviceNotFound</c>: device not found.</summary>
        DeviceNotFound = 504,

        /// <summary>AutoCAD's <c>eNoCurrentConfig</c>: no current config.</summary>
        NoCurrentConfig = 505,

        /// <summary>AutoCAD's <c>eNullPtr</c>: null ptr.</summary>
        NullPtr = 506,

        /// <summary>AutoCAD's <c>eNoLayout</c>: no layout.</summary>
        NoLayout = 507,

        /// <summary>AutoCAD's <c>eIncompatiblePlotSettings</c>: incompatible plot settings.</summary>
        IncompatiblePlotSettings = 508,

        /// <summary>AutoCAD's <c>eNonePlotDevice</c>: none plot device.</summary>
        NonePlotDevice = 509,

        /// <summary>AutoCAD's <c>eNoMatchingMedia</c>: no matching media.</summary>
        NoMatchingMedia = 510,

        /// <summary>AutoCAD's <c>eInvalidView</c>: invalid view.</summary>
        InvalidView = 511,

        /// <summary>AutoCAD's <c>eInvalidWindowArea</c>: invalid window area.</summary>
        InvalidWindowArea = 512,

        /// <summary>AutoCAD's <c>eInvalidPlotArea</c>: invalid plot area.</summary>
        InvalidPlotArea = 513,

        /// <summary>AutoCAD's <c>eCustomSizeNotPossible</c>: custom size not possible.</summary>
        CustomSizeNotPossible = 514,

        /// <summary>AutoCAD's <c>ePageCancelled</c>: page cancelled.</summary>
        PageCancelled = 515,

        /// <summary>AutoCAD's <c>ePlotCancelled</c>: plot cancelled.</summary>
        PlotCancelled = 516,

        /// <summary>AutoCAD's <c>eInvalidEngineState</c>: invalid engine state.</summary>
        InvalidEngineState = 517,

        /// <summary>AutoCAD's <c>ePlotAlreadyStarted</c>: plot already started.</summary>
        PlotAlreadyStarted = 518,

        /// <summary>AutoCAD's <c>eNoErrorHandler</c>: no error handler.</summary>
        NoErrorHandler = 519,

        /// <summary>AutoCAD's <c>eInvalidPlotInfo</c>: invalid plot info.</summary>
        InvalidPlotInfo = 520,

        /// <summary>AutoCAD's <c>eNumberOfCopiesNotSupported</c>: number of copies not supported.</summary>
        NumberOfCopiesNotSupported = 521,

        /// <summary>AutoCAD's <c>eLayoutNotCurrent</c>: layout not current.</summary>
        LayoutNotCurrent = 522,

        /// <summary>AutoCAD's <c>eGraphicsNotGenerated</c>: graphics not generated.</summary>
        GraphicsNotGenerated = 523,

        /// <summary>AutoCAD's <c>eCannotPlotToFile</c>: cannot plot to file.</summary>
        CannotPlotToFile = 524,

        /// <summary>AutoCAD's <c>eMustPlotToFile</c>: must plot to file.</summary>
        MustPlotToFile = 525,

        /// <summary>AutoCAD's <c>eNotMultiPageCapable</c>: not multi page capable.</summary>
        NotMultiPageCapable = 526,

        /// <summary>AutoCAD's <c>eBackgroundPlotInProgress</c>: background plot in progress.</summary>
        BackgroundPlotInProgress = 527,

        /// <summary>AutoCAD's <c>eSubSelectionSetEmpty</c>: sub selection set empty.</summary>
        SubSelectionSetEmpty = 550,

        /// <summary>AutoCAD's <c>eNoIntersections</c>: no intersections.</summary>
        NoIntersections = 551,

        /// <summary>AutoCAD's <c>eEmbeddedIntersections</c>: embedded intersections.</summary>
        EmbeddedIntersections = 552,

        /// <summary>AutoCAD's <c>eInvalidObjectId</c>: invalid object id.</summary>
        InvalidObjectId = 600,

        /// <summary>AutoCAD's <c>eInvalidXrefObjectId</c>: invalid xref object id.</summary>
        InvalidXrefObjectId = 601,

        /// <summary>AutoCAD's <c>eNoViewAssociation</c>: no view association.</summary>
        NoViewAssociation = 602,

        /// <summary>AutoCAD's <c>eNoLabelBlock</c>: no label block.</summary>
        NoLabelBlock = 603,

        /// <summary>AutoCAD's <c>eUnableToSetViewAssociation</c>: unable to set view association.</summary>
        UnableToSetViewAssociation = 604,

        /// <summary>AutoCAD's <c>eUnableToGetViewAssociation</c>: unable to get view association.</summary>
        UnableToGetViewAssociation = 605,

        /// <summary>AutoCAD's <c>eUnableToSetLabelBlock</c>: unable to set label block.</summary>
        UnableToSetLabelBlock = 606,

        /// <summary>AutoCAD's <c>eUnableToGetLabelBlock</c>: unable to get label block.</summary>
        UnableToGetLabelBlock = 607,

        /// <summary>AutoCAD's <c>eUnableToRemoveAssociation</c>: unable to remove association.</summary>
        UnableToRemoveAssociation = 608,

        /// <summary>AutoCAD's <c>eUnableToSyncModelView</c>: unable to sync model view.</summary>
        UnableToSyncModelView = 609,

        /// <summary>AutoCAD's <c>eDataLinkAdapterNotFound</c>: data link adapter not found.</summary>
        DataLinkAdapterNotFound = 650,

        /// <summary>AutoCAD's <c>eDataLinkInvalidAdapterId</c>: data link invalid adapter id.</summary>
        DataLinkInvalidAdapterId = 651,

        /// <summary>AutoCAD's <c>eDataLinkNotFound</c>: data link not found.</summary>
        DataLinkNotFound = 652,

        /// <summary>AutoCAD's <c>eDataLinkBadConnectionString</c>: data link bad connection string.</summary>
        DataLinkBadConnectionString = 653,

        /// <summary>AutoCAD's <c>eDataLinkNotUpdatedYet</c>: data link not updated yet.</summary>
        DataLinkNotUpdatedYet = 654,

        /// <summary>AutoCAD's <c>eDataLinkSourceNotFound</c>: data link source not found.</summary>
        DataLinkSourceNotFound = 655,

        /// <summary>AutoCAD's <c>eDataLinkConnectionFailed</c>: data link connection failed.</summary>
        DataLinkConnectionFailed = 656,

        /// <summary>AutoCAD's <c>eDataLinkSourceIsWriteProtected</c>: data link source is write protected.</summary>
        DataLinkSourceIsWriteProtected = 658,

        /// <summary>AutoCAD's <c>eDataLinkOtherError</c>: data link other error.</summary>
        DataLinkOtherError = 660,

        /// <summary>AutoCAD's <c>eSecInitializationFailure</c>: sec initialization failure.</summary>
        SecInitializationFailure = 1001,

        /// <summary>AutoCAD's <c>eSecErrorReadingFile</c>: sec error reading file.</summary>
        SecErrorReadingFile = 1002,

        /// <summary>AutoCAD's <c>eSecErrorWritingFile</c>: sec error writing file.</summary>
        SecErrorWritingFile = 1003,

        /// <summary>AutoCAD's <c>eSecInvalidDigitalId</c>: sec invalid digital id.</summary>
        SecInvalidDigitalId = 1101,

        /// <summary>AutoCAD's <c>eSecErrorGeneratingTimestamp</c>: sec error generating timestamp.</summary>
        SecErrorGeneratingTimestamp = 1102,

        /// <summary>AutoCAD's <c>eSecErrorComputingSignature</c>: sec error computing signature.</summary>
        SecErrorComputingSignature = 1103,

        /// <summary>AutoCAD's <c>eSecErrorWritingSignature</c>: sec error writing signature.</summary>
        SecErrorWritingSignature = 1104,

        /// <summary>AutoCAD's <c>eSecErrorEncryptingData</c>: sec error encrypting data.</summary>
        SecErrorEncryptingData = 1201,

        /// <summary>AutoCAD's <c>eSecErrorCipherNotSupported</c>: sec error cipher not supported.</summary>
        SecErrorCipherNotSupported = 1202,

        /// <summary>AutoCAD's <c>eSecErrorDecryptingData</c>: sec error decrypting data.</summary>
        SecErrorDecryptingData = 1203,

        /// <summary>AutoCAD's <c>eInternetBase</c>: internet base.</summary>
        InternetBase = 20000,

        /// <summary>AutoCAD's <c>eInternetOK</c>: internet OK.</summary>
        InternetOK = 20000,

        /// <summary>AutoCAD's <c>eInternetInCache</c>: internet in cache.</summary>
        InternetInCache = 20001,

        /// <summary>AutoCAD's <c>eInternetFileNotFound</c>: internet file not found.</summary>
        InternetFileNotFound = 20002,

        /// <summary>AutoCAD's <c>eInternetBadPath</c>: internet bad path.</summary>
        InternetBadPath = 20003,

        /// <summary>AutoCAD's <c>eInternetTooManyOpenFiles</c>: internet too many open files.</summary>
        InternetTooManyOpenFiles = 20004,

        /// <summary>AutoCAD's <c>eInternetFileAccessDenied</c>: internet file access denied.</summary>
        InternetFileAccessDenied = 20005,

        /// <summary>AutoCAD's <c>eInternetInvalidFileHandle</c>: internet invalid file handle.</summary>
        InternetInvalidFileHandle = 20006,

        /// <summary>AutoCAD's <c>eInternetDirectoryFull</c>: internet directory full.</summary>
        InternetDirectoryFull = 20007,

        /// <summary>AutoCAD's <c>eInternetHardwareError</c>: internet hardware error.</summary>
        InternetHardwareError = 20008,

        /// <summary>AutoCAD's <c>eInternetSharingViolation</c>: internet sharing violation.</summary>
        InternetSharingViolation = 20009,

        /// <summary>AutoCAD's <c>eInternetDiskFull</c>: internet disk full.</summary>
        InternetDiskFull = 20010,

        /// <summary>AutoCAD's <c>eInternetFileGenericError</c>: internet file generic error.</summary>
        InternetFileGenericError = 20011,

        /// <summary>AutoCAD's <c>eInternetValidUrl</c>: internet valid url.</summary>
        InternetValidUrl = 20012,

        /// <summary>AutoCAD's <c>eInternetNotAnUrl</c>: internet not an url.</summary>
        InternetNotAnUrl = 20013,

        /// <summary>AutoCAD's <c>eInternetNoWinInternet</c>: internet no win internet.</summary>
        InternetNoWinInternet = 20014,

        /// <summary>AutoCAD's <c>eInternetOldWinInternet</c>: internet old win internet.</summary>
        InternetOldWinInternet = 20015,

        /// <summary>AutoCAD's <c>eInternetNoInternetSupport</c>: internet no internet support.</summary>
        InternetNoInternetSupport = 20016,

        /// <summary>AutoCAD's <c>eInternetNotImplemented</c>: internet not implemented.</summary>
        InternetNotImplemented = 20017,

        /// <summary>AutoCAD's <c>eInternetProtocolNotSupported</c>: internet protocol not supported.</summary>
        InternetProtocolNotSupported = 20018,

        /// <summary>AutoCAD's <c>eInternetCreateInternetSessionFailed</c>: internet create internet session failed.</summary>
        InternetCreateInternetSessionFailed = 20019,

        /// <summary>AutoCAD's <c>eInternetInternetSessionConnectFailed</c>: internet internet session connect failed.</summary>
        InternetInternetSessionConnectFailed = 20020,

        /// <summary>AutoCAD's <c>eInternetInternetSessionOpenFailed</c>: internet internet session open failed.</summary>
        InternetInternetSessionOpenFailed = 20021,

        /// <summary>AutoCAD's <c>eInternetInvalidAccessType</c>: internet invalid access type.</summary>
        InternetInvalidAccessType = 20022,

        /// <summary>AutoCAD's <c>eInternetFileOpenFailed</c>: internet file open failed.</summary>
        InternetFileOpenFailed = 20023,

        /// <summary>AutoCAD's <c>eInternetHttpOpenRequestFailed</c>: internet http open request failed.</summary>
        InternetHttpOpenRequestFailed = 20024,

        /// <summary>AutoCAD's <c>eInternetUserCancelledTransfer</c>: internet user cancelled transfer.</summary>
        InternetUserCancelledTransfer = 20025,

        /// <summary>AutoCAD's <c>eInternetHttpBadRequest</c>: internet http bad request.</summary>
        InternetHttpBadRequest = 20026,

        /// <summary>AutoCAD's <c>eInternetHttpAccessDenied</c>: internet http access denied.</summary>
        InternetHttpAccessDenied = 20027,

        /// <summary>AutoCAD's <c>eInternetHttpPaymentRequired</c>: internet http payment required.</summary>
        InternetHttpPaymentRequired = 20028,

        /// <summary>AutoCAD's <c>eInternetHttpRequestForbidden</c>: internet http request forbidden.</summary>
        InternetHttpRequestForbidden = 20029,

        /// <summary>AutoCAD's <c>eInternetHttpObjectNotFound</c>: internet http object not found.</summary>
        InternetHttpObjectNotFound = 20030,

        /// <summary>AutoCAD's <c>eInternetHttpBadMethod</c>: internet http bad method.</summary>
        InternetHttpBadMethod = 20031,

        /// <summary>AutoCAD's <c>eInternetHttpNoAcceptableResponse</c>: internet http no acceptable response.</summary>
        InternetHttpNoAcceptableResponse = 20032,

        /// <summary>AutoCAD's <c>eInternetHttpProxyAuthorizationRequired</c>: internet http proxy authorization required.</summary>
        InternetHttpProxyAuthorizationRequired = 20033,

        /// <summary>AutoCAD's <c>eInternetHttpTimedOut</c>: internet http timed out.</summary>
        InternetHttpTimedOut = 20034,

        /// <summary>AutoCAD's <c>eInternetHttpConflict</c>: internet http conflict.</summary>
        InternetHttpConflict = 20035,

        /// <summary>AutoCAD's <c>eInternetHttpResourceGone</c>: internet http resource gone.</summary>
        InternetHttpResourceGone = 20036,

        /// <summary>AutoCAD's <c>eInternetHttpLengthRequired</c>: internet http length required.</summary>
        InternetHttpLengthRequired = 20037,

        /// <summary>AutoCAD's <c>eInternetHttpPreconditionFailure</c>: internet http precondition failure.</summary>
        InternetHttpPreconditionFailure = 20038,

        /// <summary>AutoCAD's <c>eInternetHttpRequestTooLarge</c>: internet http request too large.</summary>
        InternetHttpRequestTooLarge = 20039,

        /// <summary>AutoCAD's <c>eInternetHttpUriTooLong</c>: internet http uri too long.</summary>
        InternetHttpUriTooLong = 20040,

        /// <summary>AutoCAD's <c>eInternetHttpUnsupportedMedia</c>: internet http unsupported media.</summary>
        InternetHttpUnsupportedMedia = 20041,

        /// <summary>AutoCAD's <c>eInternetHttpServerError</c>: internet http server error.</summary>
        InternetHttpServerError = 20042,

        /// <summary>AutoCAD's <c>eInternetHttpNotSupported</c>: internet http not supported.</summary>
        InternetHttpNotSupported = 20043,

        /// <summary>AutoCAD's <c>eInternetHttpBadGateway</c>: internet http bad gateway.</summary>
        InternetHttpBadGateway = 20044,

        /// <summary>AutoCAD's <c>eInternetHttpServiceUnavailable</c>: internet http service unavailable.</summary>
        InternetHttpServiceUnavailable = 20045,

        /// <summary>AutoCAD's <c>eInternetHttpGatewayTimeout</c>: internet http gateway timeout.</summary>
        InternetHttpGatewayTimeout = 20046,

        /// <summary>AutoCAD's <c>eInternetHttpVersionNotSupported</c>: internet http version not supported.</summary>
        InternetHttpVersionNotSupported = 20047,

        /// <summary>AutoCAD's <c>eInternetInternetError</c>: internet internet error.</summary>
        InternetInternetError = 20048,

        /// <summary>AutoCAD's <c>eInternetGenericException</c>: internet generic exception.</summary>
        InternetGenericException = 20049,

        /// <summary>AutoCAD's <c>eInternetUnknownError</c>: internet unknown error.</summary>
        InternetUnknownError = 20050,

        /// <summary>AutoCAD's <c>eAlreadyActive</c>: already active.</summary>
        AlreadyActive = 20051,

        /// <summary>AutoCAD's <c>eAlreadyInactive</c>: already inactive.</summary>
        AlreadyInactive = 20052,
    }
}
